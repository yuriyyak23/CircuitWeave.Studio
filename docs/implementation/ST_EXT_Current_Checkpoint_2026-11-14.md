# External tools: исторический локальный checkpoint, 14–15 ноября 2026

> Исторический журнал наблюдений, а не текущий статус установки, CI или UI.
> Актуальные границы и очередь: [roadmap](../roadmap/External_Tools_Adoption_2026-11-10.md)
> и [integration queue](../roadmap/External_Tools_Integration_Queue.md).
> Proof/evidence выполняется отдельно; source execution Slang/Yosys остаётся Blocked.

## 2026-11-15 · IP Providers discoverability and CSR accessibility

The IP Providers empty state now routes explicitly to the passive Tool Center.
The action requires a current accepted workspace, current epoch, no stale
warning and no active load; its handler only changes the visible panel. UX11
checks positive and stale/missing/busy guards; WinUI3v2 Release built with 0
errors/147 warnings and UX11 passed. The CSR candidate receipt view now exposes
unique AutomationNames for empty states, trust/status labels, digest and
bounded run-HWIR sections; also checked by UX11. Native UIA/Narrator and
click-through remain unverified. No EDA or proof/evidence was run.

## 2026-11-15 · First-run external-tool setup guidance

Tool Center now explains the empty-profile state and clearly separates local
executable pins, installation declarations and optional download metadata; it
provides an explicit route to Advanced inventory. Startup profile create/read
failures and selected profile/report permission errors fail closed with
actionable wording that does not echo the selected absolute path. A synthetic
profile-path creation failure and safe access-denied messages pass the
ToolProviders suite (240 assertions). WinUI3v2 Release built with 0 errors/148
warnings and UX11 passed. This is not a real ACL-deny or clean-profile native
GUI test; those remain open. No EDA/proof ran.

## 2026-11-15 · Reuse existing installation during setup

The WinUI startup prompt now receives the loaded `ExternalToolStartupSettings`
snapshot. For an empty local profile with extracted binary declarations, it
uses the selected report path and offers profile generation for that existing
installation; it no longer recommends installing the core package again.
ToolProviders smoke passed 241 assertions, including non-default report path,
existing binary declarations and “no reinstall” controls. WinUI3v2 Release
build passed with 0 errors/149 warnings; UX11 passed, including the parallel
FuseSoC AutomationName completeness check. This is not native dialog
acceptance. No EDA/proof ran.

## 2026-11-15 · Formal report route and installation accessibility

Verification dashboard now provides an explicit action from a producer formal
candidate to its exact manifest-bound report. Project revision, report ID/path,
SHA-256 and byte length are rechecked before bounded preview. Arbitrary JSON is
Blocked as an unsupported native SBY/EQY/MCY file set; no tool launch occurs.
EXT06 passed 65 cases, EXT08 handoff self-test passed, EXT14 publication smoke
passed, and a fresh synthetic producer bundle opened in Studio's EXT08 probe
with the linked report's exact hash/length while remaining StructuralOnly /
Formal NotRun. WinUI3v2 Release built with 0 errors/146 warnings. Manual
UIA/Narrator remains open.

Installation Report's path/load/read/cancel/status controls now expose unique
AutomationNames; UX11 and a separate WinUI3v2 Release build passed (0 errors,
146 warnings). Manual UI Automation/Narrator remains open. These results do not
change the separate isolation-proof status: Slang/Yosys source execution stays
Blocked pending independent tests on actual pinned tools.

## 2026-11-15 · Verilator inventory and downloader metadata

`install.py --refresh-inventory --dest "C:\Users\Yuriy\Desktop\CircuitWeave ExTool"`
now derives a Verilator executable declaration only when the parent OSS CAD
Suite entry matches the locked release/archive and `verilator_bin.exe` is a
bounded regular sibling of the expected Yosys executable. The primary local
report now records executable digest
`3e8b7aaf870ff3eb11ea0cc6df7499df1d841812a56d23fdb7e0b2921822797a`; the
reported `2026-11-10` version is the suite package version, not Verilator's CLI
version. Tool Center keeps it `Reported installation · uninspected`; no pin,
runtime map, capability, version invocation, or launch is inferred. Real
Verilator runtime/dependency and fixed-version support remain TODO.

`ExternalDownloadReportReader` now retains bounded priority, mode, `included_in`,
note, error and reason metadata. Tool Center Advanced Details shows bounded
status and catalog classification/description fields; raw error/reason text and
signed URL fields are not rendered. None affect installation or approval.
Installer unit tests: 19 passed, 1 platform skip. ToolProviders smoke: 213
assertions passed. WinUI Release build: 0 errors, 120 warnings; UX11 projection
self-test passed. Source execution remains Blocked and the independent pinned
snapshot/alias/config/network/child-process/race/cleanup proof was not run.

## 2026-11-15 · catalog cards and inventory-only startup declarations

Downloader-only IDs now render readable ASCII-neutralized Tool Center titles
and map known catalog groups into the existing category filters; uncommon raw
groups remain visible in Advanced Details. IDs remain searchable and their only
stage is `Download metadata only`. The profile loader compares
installation declarations only when that ID is explicitly pinned. This fixes a
real startup regression where a derived Verilator inventory row marked the
otherwise current machine profile incomplete. Regression smoke includes an
unpinned Verilator declaration alongside configured providers and still rejects
missing/mismatched declarations for a configured pin. Actual `--validate-startup`
passes with 16 declarations and 64 downloader records, and confirms no EDA
executable launched. ToolProviders smoke: 213 assertions; modernized WinUI
Release build: 0 errors, 121 warnings; UX11 projection smoke passes. No
proof/evidence or source execution was performed.

## 2026-11-15 · Verilator passive inspection and downloader area filters

The Tool Center’s existing passive `Inspect file` action is verified for the
derived Verilator report entry. UX11 accepts only the exact declared path with
native x64 PE bytes, labels it `ObservedUnpinned`, and rejects an unrelated
path, non-PE, or blocked report declaration. The actual primary report entry
was opened only for PE/SHA inspection; computed SHA matched the declared value
and no Verilator CLI was launched. No version, runtime dependency closure, pin,
or execution capability follows from the observation.

Advanced Details shows profile and report-declared executable paths/version
separately, and separates executable SHA pin from inventory SHA; it displays
the optional parent `packageId`, package release
and archive digest. The labels distinguish package metadata from a CLI version
observation. `InstallationReportReader` keeps these fields bounded and filters
control/format characters. The actual Verilator entry shows parent package
`oss-cad-suite`, release `2026-11-10`, and separate archive/executable hashes.

The downloader catalog’s nine groups now each have an area filter in the
modernized Tool Center: baseline→HDL, verification, viewers, physical/ASIC→
Physical, analog, FPGA, multiphysics and PDK. UX11 verifies each projection
remains `DownloadMetadata` without a host capability. The 219-assertion
ToolProviders run, including actual install-report Verilator PE/SHA inspection,
passes. After the report metadata detail additions, modernized WinUI Release
build passes with 0 errors and 124 warnings; UX11 projection self-test and
actual startup validation pass again. This is catalog
discovery and passive identity only, not external execution or proof/evidence.

## 2026-11-15 · installed formal-tool inventory

Installer refresh now observes exact `sby.exe`, `eqy.exe`, and `mcy.exe`
siblings only when the OSS CAD Suite installation report matches the locked
package release/archive and Yosys anchor. It records the package SHA and each
executable SHA separately as inventory, never as a pin. The primary and
separate `final` installation reports were refreshed; all three declared
executable bytes matched in both copies. Release smoke checked each ID/path/
package/version/hash without launching it. Tool Center still routes SBY/EQY/MCY
to their bounded report readers and displays `ReportedInstallation`, with no
execution capability. UX11 checks all three routes remain report-only.

Installer tests: 20 passed, 1 platform skip. ToolProviders actual-report smoke:
222 assertions for each install copy; startup validation accepts the primary
report with 19 declarations and 64 download records. WinUI Release build: 0
errors, 124 warnings; UX11 passes. No formal tools, proof, or evidence ran.

## 2026-11-15 · bindings declaration handoff

The modernized bindings UI now exposes owner-bound selection for SystemRDL,
PeakRDL dumps and FuseSoC cores, plus Bender manifest/lock and Edalize config
raw preview panels. Selection and reading are separate gestures; picker cancel
preserves the current selection, successful selection clears the old snapshot,
and displayed paths strip control/format characters. Existing readers continue
to enforce bounded no-follow reads and SHA rechecks. YAML, dependency and hook
content is inert; nothing is resolved or launched. Release build passed (105
warnings, 0 errors). Native picker/ACL/accessibility and hostile-content UI
checks remain open in `docs/roadmap/External_Tools_Refactor_Plan.md`.

The separate `docs/roadmap/external-tools-isolation-evidence/` folder owns the pinned
slang-server/Yosys isolation evidence prompt and acceptance criteria. Source
execution stays **Blocked** pending that independent evidence; this UI work is
not security-boundary proof.

## 2026-11-15 · PowerControl run-HWIR WinUI projection

The CSR receipt view now renders `StudioWorkspaceSession.CsrCandidateRunHwir`
as a separate bounded graph observation: artifact identity/SHA, node and edge
counts, the limited top-module display-ID match, and the first 100 nodes/edges.
It reads only the accepted in-memory DTO, suppresses unsupported project IDs,
and labels the view `STRUCTURAL ONLY / Formal NotRun`; it remains separate from
the default published HWIR preview and does not imply equivalence. UX11
synthetic exact-project and missing-data checks pass. The modernized WinUI
Release build passes with 107 warnings and 0 errors. Native project-switch,
layout and accessibility checks remain open.

## 2026-11-15 · GTKWave shared-host panel alignment

The modernized waveform panel no longer accepts editable GTKWave executable,
SHA, library or version fields. It displays those values as profile declarations,
keeps the inventory suggestion limited to selecting the explicitly labeled
demo trace, and offers a cancellable current-runtime recheck against the
configured hashes. The explicit open gesture rechecks runtime bytes again and
then delegates actual version, waveform-byte validation and process handoff to
the accepted shared host/one-use preview token. Project trace selection,
source identity, P00 byte-list checks, bounded VCD readers and Surfer preview
remain separate. Release build passes with 113 warnings and 0 errors; UX11
self-test passes. Native click/receipt/close timing and accessibility remain
open; this code change does not claim to reproduce or resolve the historical
long-busy observation.

## 2026-11-15 · Formal report root picker

`FormalReportPanel` now selects its local report root through an owner-bound
folder picker and renders the selected path as a sanitized read-only label.
Cancel and picker/ACL failure preserve the previous root/capture; success clears
the old observation and still requires explicit file selection and Read.
`NativeFormalFileCapture` remains the path/byte authority. Release build passes
with 113 warnings and 0 errors; UX11 smoke passes the bidi/control-path case.
Native picker behavior remains part of the outstanding accessibility QA.

### Shared host composition follow-up

`ExternalToolHostSession` now builds one trusted in-memory registry and one
approval bridge for Graphviz and CIRCT from profile pins only. Graphviz uses
fixed `-V`/`-Tsvg` actions and routes the adapter's fixed temporary workdir
request into the selected trusted host workdir; DOT remains bounded and SVG
candidate-only. CIRCT is registered only with both executable pin and runtime
map, while incomplete configuration is reported. ToolProviders Release smoke
passed 149 assertions; GraphLayout Release smoke passed with a fake runner,
including consent refusal, mismatch, sanitization and cancellation. No installed
EDA tool was launched and this does not mount a universal UI or prove isolation.

### Follow-up: independent review and formal terminal record

Graphviz bridge integration follow-up: `ToolProviders.External.GraphvizApprovedHost`
now routes fixed version/render actions through the shared registry and one-use
approval gate; bounded DOT is supplied as stdin and SVG output passes the
existing fixed-doctype handling and strict sanitizer. GraphLayout smoke passed
its native fixture for explicit-consent denial, exact-version mismatch, malicious
SVG refusal and positive candidate rendering. This fixture is not the installed
pinned Graphviz and does not qualify its runtime/plugin closure, host UI consent,
publisher identity, isolation or hardware semantics. Cancellation during a hanging
fixture render now propagates as caller cancellation; this does not prove process
tree control or installed Graphviz behavior. See integration queue.

Inventory follow-up: installation declarations now reject Unicode control,
format/bidi and line/paragraph separator characters in displayed IDs and values;
ordinary Unicode remains supported. ToolProviders Release smoke passed 124
assertions and both actual installation-report validators passed 128 each;
link creation was skipped where unavailable. Reports remain untrusted metadata
and this does not grant launch permission. Independent integration audit also
found a historical Graphviz bridge outside the shared registry; consolidation
and its path-replacement limitation are recorded in the integration queue.

CIRCT profile identity follow-up: `id: circt` now rejects an executable whose
basename is not `circt-opt.exe`; a `firtool.exe` profile needs a distinct tool
identity and pin. ToolProviders Release smoke passed 129 assertions, including
the negative alias profile. The later CIRCT runtime/version follow-up below
adds bounded runtime pins and a fixed version-only probe; it still does not
qualify compiler transformations or RTL. See the integration queue.

**CIRCT runtime/version follow-up (later 2026-11-14):** profile generator and
reader now bind `circt-opt.exe` plus every direct DLL in the same `bin` folder
under a canonical runtime identity. Inventory bounds: 4096 directory entries,
32 DLLs, 512 MiB aggregate; executable and DLLs must be native AMD64 PE32+ on
Windows. The primary installation profile has 11 pinned files and identity
`9C774DBF5D2A9C58F2578037D858A7AB36A2C7F5033F0E95D3A29E9A528B4FE5`; a
read-only profile validator matched all file hashes. The separate `final`
installation generated to a temporary profile and independently matched the
same GTKWave, Yosys and CIRCT identities; it did not replace the primary paths.
The active per-user JSON
was regenerated by the existing setup script after confirming all prior pins
and four existing execution-limit values matched the generated profile; only
the CIRCT runtime map/cap and generation timestamp were new. Startup then
reported 13 installation declarations, 64 downloader rows and no setup issue.
The new `--probe-circt` host action requires explicit approval, runs only fixed
`circt-opt.exe --version` through the common bounded approval bridge (10 s,
16 KiB output cap), and produced `CIRCT firtool-1.163.0`; fixture controls
cover consent refusal, fixed argv and version mismatch. Result is a version
observation only. No source was passed; this does not qualify DLL/plugin
closure, publisher identity, transformations or RTL. The direct DLL map is not
a race-proof process boundary. ToolProviders Release smoke now passes 140
assertions, including refusal when the pinned version appears only in a longer
unrelated output line. See setup architecture and integration queue.

Two additional data-only iterations passed on 2026-11-14. EXT07 fixture IP
catalog rejects multi-core dependency cycles while retaining acyclic and
external-reference declarations (52/52 Release tests). BindingsExplorer now
captures explicitly selected `Bender.yml`/`.yaml`/`.lock` bytes with bounded
strict-UTF8 preview and stale recheck; its Release smoke read the actual PULP
AXI and common-cells manifests and exercised malformed, stale, cancellation,
size and inert-content controls. These readers do not resolve YAML or run
tools/hooks/network, and the WinUI handoff remains for the modernized client.

Code-only security review of the selected-file readers found a TOCTOU window
between component reparse checks and pathname open in their shared byte reader.
Junction/symlink replacement can redirect a data-only preview if a concurrent
writer controls a parent path. This is not an execution boundary, and must not
be used to confine reads of sensitive/privileged files; no deterministic race
test or handle-relative no-follow implementation was added in this iteration.

GTKWave runtime discovery now bounds the combined bin/lib traversal to 16,384
entries and lib depth to 32, including non-DLL entries. Final pinned-runtime
inspection passed the limits and recovery controls, stale, PE, cancellation and
junction checks (329 DLL). The full producer-origin P00 handoff harness passed
again after the final shared-bin budget adjustment: pinned GTKWave handoff of
the producer-origin P00 AddWord trace passed, with 41 pinned-suite entries,
58 Windows modules, lifecycle/cleanup, stale/cancel/consent/version and the
traversal/PE/junction negatives. GUI Studio was not verified. ToolProviders
Release smoke passed 119 assertions with link-creation skips. See
[EXT03](EXT03_Viewers.md) for scope and limitations; this is not isolation,
complete dependency closure or proof of waveform/RTL semantics.

Fresh Windows Core Release build passed (0 warnings/errors), and the Core
smoke passed. EXT06 Release passed 64 fixture cases plus capture after requiring
complete SBY DONE records and rejecting a malformed additional record. No EDA
tool ran in that suite and native PASS remains unqualified. The independent
security review reran Release no-build Slang refusal and pinned Yosys version,
source/hook refusal, positive script control, runtime mutation and cancellation
checks; these do not close the previously demonstrated outside-read gap.
Current source execution remains **Blocked**. The old Windows checkpoint is
explicitly historical. The Studio checkout has no `.git`, so this local result
cannot be tied to an upstream commit. The two latest known main Actions runs
still report failure without job steps or log URLs; the cause is unknown.

Это результаты текущей Windows-копии, не автоматический статус upstream и не завершение всех ST-EXT-00–08. В Studio отсутствует `.git`; anonymous GitHub requests ранее возвращали 404. Последующая проверка подключённым GitHub app установила, что репозиторий private, и прочитала CI состояние на remote main; см. ниже. Producer и HybridCPU Compilers не изменялись.

### Authenticated GitHub Actions recheck (2026-11-14)

Подключённый GitHub app подтвердил, что `yuriyyak23/CircuitWeave-Studio` —
private repository. Remote `main` сейчас указывает на
`76b2b3b0b7d6d32cc93bb8dbfe0ea18b20958775` от 2026-11-11; локальный Studio
snapshot не содержит `.git` и более поздние локальные изменения не привязаны
к этому upstream SHA. Свежие найденные workflow runs для ST-EXT-00–09 на
remote main и предыдущих PR commits завершились `failure`; GitHub API вернул
jobs без step records (`steps: null`/empty), а скачивание job log вернуло
`404 BlobNotFound`. Поэтому CI не доказывает запуск сборки или assertions и
не позволяет определить причину. Последний найденный EXT15 release-candidate
run `42912452854` на commit `3543c9ce57e71e5e937c53d6e5171041dce093c7`
завершился failure без step records; download job log вернул `404 BlobNotFound`.
Local Windows passes остаются
отдельными от CI; CI/provisioning outcome не квалифицирован.

**Повторный Actions запуск (2026-11-14):** GitHub App успешно повторно запустил
failed jobs `studio-net11` (run `43071852927`) и `ext-st00-baseline`
(run `43071852772`) на том же remote commit. Все четыре новые job records
завершились `failure` с `steps: null`/пустым массивом и `logs_url: null`;
загрузка лога `studio-net11` вернула `404 BlobNotFound`. Это подтверждает
повторяемый pre-step runner/service failure, но не его причину и не результат
компиляции/tests. Локальные проверки остаются единственным исполненным
свидетельством для текущего uncommitted snapshot.

**Свежая read-only boundary readiness (2026-11-14):** `Win32_OptionalFeature`
показывает `Containers-DisposableClientVM`, `Microsoft-Hyper-V` и
`HypervisorPlatform` выключенными (`InstallState=2`); `VirtualMachinePlatform`
и WSL включены (`InstallState=1`), гипервизор присутствует, Ubuntu WSL сейчас
остановлена. `WindowsSandbox.exe` не найден. QEMU бинарник существует в
`C:\Program Files\qemu`, но подходящий guest image не найден на Desktop; его
предыдущее Authenticode наблюдение `UnknownError` остаётся нерешённым. Ничего
не запускалось, не устанавливалось и не включалось, elevation не запрашивался.
Реальная disposable Windows boundary по-прежнему недоступна.

WSL test-host check initially found Ubuntu without `dotnet` or `node`. After
installing the pinned .NET SDK `11.0.100` under the WSL user's local data
directory (no system package or PATH change), Linux portable smokes passed:
EXT05, WebContentSecurity (197 assertions) and EXT09 (91 assertions; production
WinUI/WebView2 explicitly not run). WebContentSecurity initially emitted two
nullable warnings at the message-verifier boundary; explicit null guards now
reject missing source/current digest before forwarding, and the fresh Linux
run passed without those warnings. Node remains absent, so the Node viewer
assets harness remains unavailable. These local results do not substitute for
the missing GitHub job logs or Windows native WebView2 qualification.

Additional Linux reader coverage in the same WSL environment: EXT02 schematic
portable smoke PASS (including stale/cancelled watcher cases; one
1,200-cell benchmark sample 230.43 ms), EXT06 formal reader PASS (62 cases
plus file capture), and EXT07 IP consumer `dotnet test` PASS (51/51, 0 skipped).
The MSBuild server timed out starting for EXT06 and fell back to an in-process
build; the suite then completed successfully. EXT02/06/07 perform no EDA
execution and do not qualify producer provenance, WinUI rendering or native
formal proof.

The expanded WSL run then exposed a stale EXT03 viewer test (`StartsWith` on
the now-typed `YosysObservationCompletion`) and a runtime-null timebase path in
`SessionBoundViewerControl.TryCreate`. Updated the assertion to compare
`YosysObservationCompletionKind.Stale`; added an early null rejection before
claiming the one-use handoff receipt and a regression confirming a valid call
still succeeds afterward. The fixed EXT03 viewer suite passed 25 hermetic
cases and ToolProviders passed 119 assertions on Linux. No EDA process ran;
the test error and null input do not establish an external viewer session or
qualification.

The active Studio `Release -r win-x64` was then built with the same source
changes and output isolated under `%TEMP%\cw-wave-null-guard-winui-20261114`;
build succeeded with 0 errors. Three existing warnings remain outside the
changed waveform-control path: two nullable arguments in
`PhysicalReportProjection.cs` and one `REACTOR_HOOKS_013` in
`WorkbenchContent.cs`. The normal application output and running Studio
process were not replaced; no UI was reopened.

Fresh profile/binary reconciliation (2026-11-14): startup again read 13
installation declarations and 64 downloader metadata rows; the profile and
both primary/`final` installation-report validators passed. Independent
Windows toolchain check reported SDK `11.0.100`, MSBuild
`18.12.2-1.26529.118+297acf930`, OS build `10.0.26300`, RID `win-x64`.
PowerShell hashing found all five configured executable files present and
matching their profile SHA-256 pins: slang-server
`B257EFD3177ADF7360B942179FB8083E5ED1A37186304F23595F20CA2E73B9F3`, Verible
`ECC0944BF9E16D5037C8B4A26CC025685092BDB724A8846F35E392B19C874586`, OSS CAD
Suite/Yosys `D97C400B77E048B1EC4578FAFFED4C6D40C33BEFB2AAE30AD82AF85F635ADF41`,
GTKWave `62CEFC045DA00075D0191A094B9623BE52925454D0645D85C6CF1350B1DFB1A6`,
and firtool `8997E1567EE76FFE5BC1943DF19790ED551E0A52EC4131076F7542870F89BC85`.
The actual pinned slang-server returned `0.3.1+2ad996f` twice in its
AppContainer version smoke; an unsafe `--help` action was blocked. The pinned
Yosys harness recomputed its nine-file identity as
`5FE1B81D9D17E88223D2B23CFC9791471717B23B6C1D0D063428999B49DCBEA8`, ran
`-V` twice through bounded leases, and blocked source plus script/plugin/Tcl/
Python hooks before HDL. This is identity/version evidence and refusal coverage;
source execution remains **Blocked** because of the outside-read gap.

Reproducible commands (resolve executables and pins from the per-user profile):

```powershell
$profile = Get-Content -Raw (Join-Path $env:LOCALAPPDATA 'CircuitWeaveStudio\external-tools.local.json') | ConvertFrom-Json
$slang = $profile.tools | Where-Object id -eq 'slang-server'
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp\CircuitWeave.Studio.EXT01.Lsp.csproj -c Release --no-build --no-restore -- --slang-pinned-version $slang.executable $slang.sha256
$yosys = $profile.tools | Where-Object id -eq 'oss-cad-suite'
dotnet run --project tests\CircuitWeave.Studio.EXT02.YosysInstallation\CircuitWeave.Studio.EXT02.YosysInstallation.csproj -c Release --no-build --no-restore -- $yosys.executable $profile.yosysRuntime.libraryDirectory --blocked
```

### Startup and installation recheck (2026-11-14, later run)

After the GTKWave status-label correction, the active startup validator loaded
the current per-user profile and reported 13 installation declarations and 64
download metadata records (older 12/4 counts above are historical). The
profile validator rehashed the five executable pins, GTKWave runtime files and
Yosys plus its eight fixed DLLs; all matched, and no EDA executable was run.
The `--installation-report` validator passed 123 assertions against both the
primary installation report and the separate `final` copy. ToolProviders
smoke passed 119 assertions; link fixture cases were skipped where this
account/runner could not create links. These checks do not qualify CI or
source-execution isolation.

The same startup validator was invoked by absolute path while the process
working directory was `%TEMP%`; it loaded the same per-user profile and
adjacent installation/download reports, again without launching EDA. This
confirms current startup discovery is independent of the caller's working
directory for this packaged test executable.

## Изменения и возможности пользователя

- Startup теперь обнаруживает отсутствующий configured executable или перечисленный GTKWave/Yosys runtime file, отклоняет linked/network paths и показывает необходимость настройки. Приложение остаётся доступным. Проверка доступности не проверяет содержимое или версии и не выдаёт разрешение. Предварительная отмена не создаёт scaffold.
- GTKWave snapshot отклоняет не-PE DLL, EXE под именем DLL, чужую архитектуру и CLR; принимаются native AMD64 PE32+ DLL. Это проверка формата, не гарантия загрузки, полного dependency closure или publisher authenticity.
- Исправлена ошибка C# CS8752 в cross-probe тесте: явно указан тип элемента `params`-массива. Поведение runtime contract не менялось.
- Setup/launch инструкции согласованы с пассивной availability-проверкой и точным SDK `11.0.100` (`rollForward=disable`). Новых пользовательских абсолютных defaults не добавлено.

Профиль AppData загрузил 5 pins; основной installation report — 12 declarations; downloader — 4 записи, отдельно от установленных программ. Все пять executable профиля существуют и совпадают с SHA. Объявленные версии: slang-server `v0.3.1`, Verible `v0.0-4298-g085eef05`, OSS CAD Suite `2026-11-10`, GTKWave `4.0.0-prealpha`, CIRCT `firtool-1.163.0`. Это декларации кроме отдельных фактических probes GTKWave/Yosys ниже. `final` не использовался как основная установка.

## Команды и результаты

Дополнительная свежая проверка генератора профиля завершилась успешно:

```powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File .\eng\external-tools\New-ExternalToolProfile.ps1 `
  -ExToolRoot 'C:\Users\Yuriy\Desktop\CircuitWeave ExTool' `
  -OutputPath 'C:\Users\Yuriy\AppData\Local\Temp\cw-profile-verify-20261114.json'
```

Результат: 5 native tool pins; GTKWave `4.0.0-prealpha`, 244 прямых DLL и EXE pins, runtime identity `1B490668ECB6CBE190A0B2EE3011EC8197446C676BB68F7FA8F5111AF10C6954`; Yosys и восемь фиксированных DLL, identity `5FE1B81D9D17E88223D2B23CFC9791471717B23B6C1D0D063428999B49DCBEA8`. GTKWave identity совпала с ранее подтверждённой runtime snapshot. Выход направлен во временный JSON, действующий профиль не перезаписывался. Генератор дополнительно проверяет native AMD64 PE32+ тип GTKWave EXE/DLL. Отдельный fixture smoke самого PowerShell генератора добавлен и прошёл; подробности и ограничения зафиксированы ниже.

Свежий `EXT01.Lsp --stage-mutation-appcontainer` сначала воспроизвёл hardlink ACL side effect. Lease исправлен: открывает, хеширует и pin’ит все файлы до ACL, отказывает при link count > 1, повторяет link-count проверку после test barrier и только затем применяет ACL. Повторный нативный probe прошёл и для hardlink до pin, и для hardlink alias, добавленного после pin: обе гонки отказали, ACL/байты внешних объектов сохранились. В том же probe подтвердились same-user file/entry mutation в незапечатанной конфигурации, отказ per-file write handle, stale hash, undeclared entry, same-leaf replacement, size limit и AppContainer read. Полные EXT01 scripted и pinned Yosys `--blocked` suites прошли; Yosys реально выполнил `-V` через 9-file lease и отказал source action до HDL. Это устраняет эти два воспроизведённых hardlink сценария, но ещё не доказывает произвольные конкурентные гонки, outside-include boundary, descendants/hooks/network или общую process boundary; slang/Yosys source execution остаётся **Blocked**. См. [EXT01](EXT01_Lsp.md).

Startup profile validators повторно сверили текущие 5 AppData pins с основной установкой: 12 installation declarations, 4 download metadata records, GTKWave direct runtime и восемь Yosys DLL — PASS; EDA не запускались. В Release WinUI интерактивно открыт Tool inventory и загружен local profile: UI показал `Startup loaded 5 local pins, 12 installation declarations and 4 untrusted download records · no launch permission`. Панель корректно обозначила downloader как metadata only. Это не было first-run UI test.

Fresh setup/inventory re-audit (2026-11-14): `.NET SDK 11.0.100`, MSBuild `18.12.2`, `win-x64`, Windows 11 Pro for Workstations build 26300. `dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -c Release --no-restore` passed all 115 assertions, including stale/missing executable and report handling, path/version mismatch, independent GTKWave/Yosys runtime-file absence, first-run scaffold/guidance, cancellation, approval denial, timeout/output limits, and the invariant that availability alone does not verify bytes or launch. Both `--validate-startup` and `--validate-profile "$env:LOCALAPPDATA\CircuitWeaveStudio\external-tools.local.json"` passed against the current primary AppData profile: 5 pins match current executable SHA-256, 12 main installation declarations, 4 downloader metadata entries, GTKWave runtime and eight fixed Yosys DLL pins; no executable was launched. `Verify-Windows.ps1` without `-Probe` returned success for the primary installation, checking recorded source commit IDs and original binary-archive SHA-256 receipts without executing EDA. The separate `final\installation-report.json` has 12 entries; all 12 declared paths exist under the `final` tree, so it is not the Studio profile's primary installation. No discrepancy found. These local checks are not CI evidence.

Interactive inventory follow-up (2026-11-14): the running WinUI app opened its Tools & integrations view and the Tool inventory page. The visible page labels the installation report as untrusted declarations and says reported paths, versions and archive hashes do not prove executable identity or permission; it separately labels downloader contents “report metadata only” and “not installations or executable pins.” No tool was launched. The UI helper later returned a screenshot for an unrelated desktop surface, so further UI interaction stopped; this is a focused inventory-page check, not full accessibility/DPI qualification or native WebView2 E2E.

EXT05 watcher теперь возвращает типизированный `Stale`/`MonitoringFailed`/`Stopped`; WaveCrux CSV панель игнорирует нормальный `Stopped`, а stale invalidation связана с актуальным monitor, не с посторонним cancellation token. Настоящий FileSystemWatcher stale event, disposal и отмена watcher startup прошли в EXT05; WinUI Release build прошёл (0 ошибок, 3 предупреждения). Интерактивный WaveCrux CSV panel lifecycle этой правкой не проверялся.

Из корня Studio, PowerShell:

```powershell
dotnet --version
dotnet build CircuitWeave.Studio.Core.slnx -c Release --nologo -v quiet
dotnet run --project tests/CircuitWeave.Studio.Smoke -c Release --no-build
dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -p:Platform=x64 -r win-x64 --nologo -v quiet
```

SDK `11.0.100`; Core build и smoke PASS. Core первоначально сообщил 4 nullable warnings. Свежий WinUI Release build после изменения общего ToolProviders проекта прошёл с 0 errors и 3 существующими предупреждениями: CS8602 и два REACTOR_DSL_001. Попытка solution-level `-r win-x64` была отклонена NETSDK1134; RID указан на проекте. Предыдущий build с открытым проверочным Studio отказал в копировании занятой DLL; после закрытия окна сборка прошла.

Для каждой console suite ниже выполнено `dotnet run --project tests/CircuitWeave.Studio.<имя> -c Release`:

| Suite | Результат |
|---|---|
| EXT00.Baseline | 27 assertions PASS; создание symlink недоступно, сценарии skipped |
| EXT01.Lsp | Scripted contract PASS; native stage/barrier probe PASS для двух hardlink окон; не реальные source sessions |
| EXT02.Schematic | Bounded graph/JSON/SVG/alias/size tests PASS, ADS/stale watcher/cancel PASS |
| EXT04.Wellen | Fresh WSL Rust suite 7/7, locked Linux release build, Windows GNU x64 cross-build and Windows explicit native IPC suite PASS; not registered, not confined, same-implementation GHW/VCD probe only |
| EXT05.BusDecode | Five built-ins, hostile CSV/path/timebase/replay/cancel and real watcher stale/disposal/start-cancel PASS; interactive lifecycle not verified |
| EXT06.FormalReports | 60 cases плюс file capture PASS; fixture reports не независимые доказательства |
| EXT08.CrossProbe | PASS после исправления CS8752; producer source→waveform mapping отсутствует |
| EXT09.WebViewer | Portable policy/security smokes PASS (91/197), Node asset smoke PASS; isolated WPF/CoreWebView2 native E2E PASS (18 assertions); production WinUI integration remains blocked |
| EXT10.ToolPanels | 25 assertions PASS, mock runner |
| ToolProviders.Smoke | 115 assertions PASS; permission denial, version/hash metadata, stale/missing files, timeout/cancel |
| WaveformViewers.Smoke | 30 cases PASS, fake runner |
| EXT03.Viewers | 26 cases PASS, fake runner |

Дополнительные команды завершились exit 0:

```powershell
dotnet test tests/CircuitWeave.Studio.EXT07.IpViews -c Release --nologo -v quiet
dotnet run --project tests/CircuitWeave.Studio.EXT12.Interop -c Release --no-build -- eng/interop-fixtures/fixed-v1
node tests/CircuitWeave.Studio.EXT09.WebViewer/ViewerAssets.smoke.cjs
dotnet run --project tests/CircuitWeave.Studio.ToolProviders.Smoke -c Release --no-build -- --validate-startup
dotnet run --project tests/CircuitWeave.Studio.ToolProviders.Smoke -c Release --no-build -- --validate-profile "$env:LOCALAPPDATA\CircuitWeaveStudio\external-tools.local.json"
```

IP/CSR: 51 tests, 0 failed/skipped. Interop: 19 synthetic fixed-fixture scenarios, включая stale/schema/digest/forged evidence. Первый запуск EXT12 без обязательного bundle argument отказал с usage; корректный запуск выше прошёл. Это не свежая producer publication и не current-main-to-main qualification. JS smoke проверяет mock DOM, не Chromium.

Субагент отдельно выполнил фактический GTKWave runtime/handoff harness на producer-origin P00 AddWord VCD (847213 bytes), version `4.0.0-prealpha`, 244 direct DLL, runtime identity `1B490668ECB6CBE190A0B2EE3011EC8197446C676BB68F7FA8F5111AF10C6954`. Version mismatch, отказ согласия, stale waveform, cancellation, changed/added/removed DLL и новые malformed PE cases прошли. После каждого нового PE negative runtime восстанавливался и снова принимался. Staged trace совпала; normal-close cleanup прошёл. Подробности в [EXT03](EXT03_Viewers.md). Это candidate trace известного файлового происхождения, не demo sample и не доказательство fidelity/эквивалентности.

WinUI проверен интерактивно через computer-use: Release apphost открыл сохранённую candidate publication, показал `STRUCTURAL ONLY`, `PROOF NOT RUN`; затем Tool inventory загрузил текущий AppData профиль и показал 5 pins, 12 installation declarations, 4 untrusted download records и отсутствие разрешения на запуск. Downloaded artifacts обозначены metadata only. Через UI инструменты не запускались. Первый запуск/missing/stale проверялись fixtures, а не изменением действующего профиля пользователя; полный accessibility/DPI и production WinUI/WebView2 integration не квалифицированы. Проверочное окно Studio остаётся открытым.

## Изменённые файлы этого checkpoint

- `src/CircuitWeave.Studio.ToolProviders/External/ExternalToolStartupSettings.cs`
- `src/CircuitWeave.Studio.ToolProviders/External/GtkWaveRuntimeSnapshot.cs`
- `src/CircuitWeave.Studio.ToolProviders/External/WindowsAppContainerReadOnlyTreeLease.cs`
- `src/CircuitWeave.Studio.Schematic/External/YosysObservationMonitor.cs`
- `eng/external-tools/New-ExternalToolProfile.ps1`
- `tests/CircuitWeave.Studio.ToolProviders.Smoke/Program.cs`
- `tests/CircuitWeave.Studio.EXT03.GtkWaveRuntime/Program.cs`
- `tests/CircuitWeave.Studio.EXT01.Lsp/StageMutationAppContainerProbe.cs`
- `tests/CircuitWeave.Studio.EXT05.BusDecode/Program.cs`
- `tests/CircuitWeave.Studio.EXT05.BusDecode/CircuitWeave.Studio.EXT05.BusDecode.csproj`
- `tests/CircuitWeave.Studio.EXT02.Schematic/Program.cs`
- `src/CircuitWeave.Studio.WinUI/Components/ExternalTools/{WaveCruxCsvPanel,FormalReportPanel,PeakRdlDumpPanel,IpBindingExamplePanel,SystemRdlSourcePanel,VeribleLintPanel,WaveformViewerPreviewPanel,YosysNetlistPanel,FuseSocCorePanel}.cs`
- `docs/implementation/EXT05_BusDecode.md`
- `tests/CircuitWeave.Studio.EXT08.CrossProbe/Program.cs`
- `docs/architecture/EXTERNAL_TOOL_SETUP.md`
- `docs/architecture/FILE_PUBLICATION_AND_LAUNCH.md`
- `docs/implementation/EXT03_Viewers.md`
- `docs/implementation/ST_EXT01_02_Independent_Review_2026-11-14.md`
- этот checkpoint и ссылка в roadmap.

## Блокировки и следующий приоритет

ST-EXT-01/02 source execution остаётся **Blocked**. Независимый [security review](ST_EXT01_02_Independent_Review_2026-11-14.md) и свежий native stage/barrier rerun подтверждают, что handle-bound ACL update удерживает проверяемые hardlink/junction гонки; actual pinned slang-server `--version` и Yosys `-V` прошли. Частичное применение DACL с отменой теперь также проверено: исходные байты читаются и временное дерево удаляется. Однако AppContainer всё ещё читает внешние host-файлы через системные ACL. Production crash recovery одноразовых runner-ов добавлен и отдельно проверен ниже; это закрывает только их ресурсный lifecycle. Полный actual pinned-tool outside-include/index/config/hooks/network/descendants/race/cancel набор с положительными контролями не выполнен. Следующий приоритет — квалификация disposable Windows Sandbox/VM или другой реальной filesystem boundary; WSL/MXC/LPAC/BFS её не заменяют.

Wellen native packaging/confinement, ROHD/WaveCrux standalone integrations, production WinUI WebView2 integration and deployment SBOM/runtime closure, and independent formal/IP/source-map producer contracts remain open. Global CSP/network policy, единый registry/approval bridge и VCD/Yosys readers сохранены. Открытие проекта не запускает hooks. Ни smoke, ни SHA, ни успешный viewer launch не доказывают C# ↔ HWIR ↔ RTL.

### AppContainer invocation-private input copies (2026-11-14)

`WindowsPinnedToolAppContainer` now validates the complete source tree against the host-created manifest, rejects links, extra/missing entries, more than 1024 entries or more than 16 MiB, and copies only the pinned relative files into a fresh invocation-private temp tree. Each copied file is hashed while it is written. The lease and child process use that private tree; the original staged tree is never ACL-mutated by this runner. The private tree is removed after the lease ends. This avoids repeated-run ACL failures caused by a new temporary AppContainer SID on a stage whose ACL was permanently restricted by an earlier invocation.

Fresh `EXT01.Lsp --handle-list-appcontainer` passed three launches against the same source stage, including a negative undeclared-entry case and the existing unrelated inheritable-handle and environment controls. `--stage-mutation-appcontainer` passed its hardlink/barrier controls. The pinned Yosys `--blocked` suite passed against the installed Windows x64 OSS CAD Suite 2026-11-10; real Yosys `-V` completed twice through fresh invocation-private source stages and the installation-tree lease while source action remained blocked. EXT01 build passed with four existing CA1416 warnings; WinUI Release x64 build passed with the existing nullable/Reactor warnings. The typed Yosys watcher smoke had a stale assertion against its former string result; it now checks `YosysObservationCompletionKind.Stale` and the Yosys suite builds and passes.

This change is not an isolation qualification. The copied source is still captured from a same-user filesystem stage, and the AppContainer still reads outside files whose ACL grants `ALL_APPLICATION_PACKAGES`; the later native differential below directly reproduced that gap through the current shared runner. Synthetic Slang/Verible controls passed, but actual Slang LSP include behavior, config/index/hooks, and network/descendant attacks remain unqualified. Production one-shot resource crash recovery was added and verified in the later section below; that does not qualify source-session crash behavior. ST-EXT-01/02 execution gates remain **Blocked**.

Изменения этого продолжения: `WindowsPinnedToolAppContainer.cs` создаёт изолированную копию дерева на каждый вызов с проверкой canonical relative paths, exact manifest, links, SHA-256, 1024 entry и 16 MiB лимитов; `HandleListAppContainerSmoke.cs` проверяет отказ на extra entry; `WindowsAppContainerReadOnlyTreeLease.cs` экспортирует внутренний лимит stage; `tests/CircuitWeave.Studio.EXT02.YosysInstallation/Program.cs` обновлён на типизированный watcher result. Проверки: EXT01 handle-list smoke (три повторных запуска и extra-file negative) PASS; EXT01 stage-mutation/barrier suite PASS; pinned Yosys `--blocked` PASS; WinUI Release x64 build PASS с 3 известными warnings. Временная `slang-server.exe` helper-copy была удалена после проверки; это была копия job-handle fixture с неверным basename/CLI, она не запускалась корректно как Slang.

Дополнение 2026-11-14: native `AppContainerProbe.cpp` был собран через локальные MSVC/Windows SDK include/lib пути. Slang version-mode smoke прошёл со всеми deny controls и `outside_open_error=5`; его harness теперь учитывает расширенные поля. Корректный fixture использовался отдельно для lint/formatter AppContainer lifecycle, включая timeout, cancellation и output quota. Реальный установленный Verible lint/format также прошёл свои live smoke suites через approved bridge/AppContainer; точные executable SHA-256 и ограничения вывода внесены в EXT01 checkpoint. Реальный `slang-server` проверен на safe `--version` action дважды; source session проверен только на fail-closed gate. Текущий ACL differential подтверждает доступ к `win.ini` из AppContainer при ambient AAP grants. Ни один из этих результатов не снимает ST-EXT-01/02 Blocked gate.

Actual pinned slang-server `0.3.1+2ad996f` was also executed twice using only the approved `--version` AppContainer action (SHA-256 `B257EFD3177ADF7360B942179FB8083E5ED1A37186304F23595F20CA2E73B9F3`); an approved `--help` action remained blocked. This verifies the pinned executable's safe identity-query path, not LSP/source containment. The synthetic native probe and live pinned Verible checks are recorded in EXT01 documentation. ST-EXT-01 source-session gate remains **Blocked**.

Актуальный ACL differential повторён через production-shared `WindowsSlangVersionAppContainerRunner` и приватный stage: host-positive и AppContainer прочитали `win.ini` (`outside_open_error=0`, `outside_read_error=0`); stage write, child и loopback остались запрещены. `Get-Acl` независимо подтвердил наследуемый ReadAndExecute для `ALL_APPLICATION_PACKAGES` и `ALL_RESTRICTED_APPLICATION_PACKAGES`. Это подтверждает, что текущая AppContainer boundary допускает ambient outside-file reads; это не свидетельство, что slang-server include реально открыл файл. Source gate остаётся **Blocked** до другого filesystem boundary и независимых реальных include/index/config/hooks/race/lifecycle negative tests.

Fresh EXT08 rerun (2026-11-14): the documented ExTool candidate directory had no `studio.project.json`, so the current local producer CLI generated a fresh pinned-Golden candidate bundle into `%TEMP%` from its `ScalarAluOps.golden.cs` and `bindings.v0.2.json`. Producer returned `candidateOnly` / HWC1413; RTL/formal/independent/accepted stages remained `NotRun`. Studio `EXT08.ProducerBundleProbe` passed five artifact pins, eight source mappings, pinned-Golden source kind, `StructuralOnly`, no candidate run, formal NotRun and tampered-HWIR refusal. The fresh EXT08 CrossProbe console suite also passed its complete current positive/negative matrix and reported no source-to-waveform producer mapping; no EDA binary ran. The old candidate output directory remains unmodified, producer source is unchanged, and neither local checkout has Git metadata to attest its exact revision.

Fresh EXT03 native GTKWave rerun (2026-11-14): the primary OSS CAD Suite runtime was recaptured (244 direct DLLs, identity `1B490668ECB6CBE190A0B2EE3011EC8197446C676BB68F7FA8F5111AF10C6954`) and its real handoff harness opened the producer-origin P00 AddWord `trace.vcd` from the ExTool artifacts. Preview-stale refusal, cancellation/no process, explicit approved staged launch with byte-identical SHA, no-consent/wrong-version, malformed PE/architecture and DLL-set negatives passed. The harness closed GTKWave and cleaned the staged file. This is viewer/runtime and provenance-aware handoff only; no waveform semantics, RTL correctness or simulation fidelity was inferred. The bundled sample remains labelled demonstration-only.

Fresh EXT04 native Wellen rerun (2026-11-14): WSL Ubuntu Rust/Cargo 1.90.0 rebuilt the locked 0.25.6 bridge offline into `/tmp`, and all 7 Rust tests passed. The same-design GHDL GHW/VCD probe returned the same 12 transitions, 1 fs timebase and X/Z values; stale digest, unknown exact signal and transition-budget overflow were refused. A Windows GNU x64 PE32+ cross-build was copied to Temp and run only by the explicit EXT04 test harness. Windows reported SHA-256 `D7254F645BA8712F6D18D7916D5C6AAED8F860B0BF16CFFDDA4C961FFD3EBCD7`; `dumpbin` showed system imports only (`KERNEL32`, `ntdll`, `msvcrt`, `bcryptprimitives`, `api-ms-win-core-synch-l1-2-0`). Managed IPC/fallback, native VCD alias/four-state/timebase, real junction rejection, transition budget, modified digest and corrupt VCD controls passed. The bridge was directly launched by the test (no approved executor, AppContainer or Job Object), is not registered, and is not a production Windows/MSVC package. Windows optional-feature state for Sandbox/Hyper-V could not be queried without elevation. The Temp executable and WSL build outputs were removed after recording results.

Fresh EXT09 rerun (2026-11-14, Windows): offline WebViewer policy smoke passed 91 assertions, WebContentSecurity smoke passed 197 assertions, and Node static/mock-DOM asset smoke passed. The Studio WinUI process was open but minimized; interactive view inspection did not proceed. Installed WebView2 runtime processes were attributable to multiple apps, so no Studio runtime identity was established. This earlier observation was superseded by the isolated native WPF/CoreWebView2 harness below; Studio WinUI runtime identity remains unestablished and production launch stays **BLOCKED**.

### EXT09 native WebView2 harness follow-up (2026-11-14)

Added standalone test-only project `tests/CircuitWeave.Studio.EXT09.WebView2.E2E`, outside the Studio solution and production composition root. It preflights locally pinned Microsoft WebView2 WPF SDK `1.0.3719.77` (Core DLL SHA-256 `7c2e9c1e2089705b55e82a3d2cd2f57c4d72774e5c9ed5eef33d6616fa8184b4`) and installed Runtime `157.0.4341.57` (EXE SHA-256 `9d3646e6bbcb4f41546179bd47c08a928f2c942b0be46f5f528f72daa056739c`); both binaries had valid Microsoft Authenticode signatures. A process-scoped Chromium resolver rule makes all hostname lookups fail, and the harness only serves exact local assets from a random temporary InPrivate profile.

Offline restore and Release build passed with zero warnings/errors. Native WPF/CoreWebView2 E2E passed 18 assertions covering approved document/assets, SVG rendering, CSP denial of `connect-src`, native message selection, pre-resolution cancellation/revocation for foreign navigation, browser exit and profile cleanup. Post-run checks found no harness profile directories or associated WebView2 processes. Studio's WinUI output uses a different Core DLL hash despite the same SDK version, so this does not qualify the production WinUI composition, deployed runtime closure/SBOM, clean-image/CI, or ARM64. EXT09 production launch remains **BLOCKED**.

Commands (local-cache restore source only):

```powershell
$packageSource = Join-Path $env:USERPROFILE '.nuget\packages\microsoft.web.webview2\1.0.3719.77'
dotnet restore tests\CircuitWeave.Studio.EXT09.WebView2.E2E\CircuitWeave.Studio.EXT09.WebView2.E2E.csproj --source $packageSource --ignore-failed-sources
dotnet build tests\CircuitWeave.Studio.EXT09.WebView2.E2E\CircuitWeave.Studio.EXT09.WebView2.E2E.csproj -c Release --no-restore
dotnet run --project tests\CircuitWeave.Studio.EXT09.WebView2.E2E\CircuitWeave.Studio.EXT09.WebView2.E2E.csproj -c Release --no-build --no-restore
```


### LPAC/BFS and Windows VM boundary research (2026-11-14)

Read-only independent review confirmed that LPAC's `ALL_APPLICATION_PACKAGES` opt-out is not a complete filesystem boundary: the existing probe denies the synthetic outside file whose DACL grants only AAP, but still reads `%WINDIR%\win.ini`, whose DACL grants both AAP and `ALL_RESTRICTED_APPLICATION_PACKAGES`. Existing BFS probes likewise read ambient outside files. Microsoft documents LPAC's AAP opt-out, but no equivalent ARP opt-out; disabling ARP in a duplicated token would be exploratory until token launch and a full ACL matrix are demonstrated. Keep LPAC/BFS as defense-in-depth/research only.

Fresh rerun of `dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp -c Release --no-build --no-restore -- --lpac-file-probe <native-fixture.exe>` passed the scripted EXT01 contract suite and reproduced the LPAC differential: host and ordinary AppContainer read the AAP-only positive-control file, requested LPAC denies that file while reading the staged tree, then LPAC still reads `win.ini` through the explicit ARP ACE (`outside_open_error=0`). This is direct local evidence for the retained-ACE gap; it does not launch a real HDL tool or test the VM candidate.

Windows Sandbox / Hyper-V is the next credible boundary candidate, but the current host cannot run it without changing machine configuration. A non-elevated `Win32_OptionalFeature` WMI read reports `Containers-DisposableClientVM=Disabled (2)`, `Microsoft-Hyper-V-All=Disabled (2)`, `Containers=Disabled (2)`, `HypervisorPlatform=Disabled (2)`, and `VirtualMachinePlatform=Enabled (1)`; Microsoft defines the numeric states in the [`Win32_OptionalFeature` reference](https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/win32-optionalfeature). `Win32_ComputerSystem.HypervisorPresent` is true, but that only establishes that the Windows hypervisor is running (the VMP/WSL path); QEMU's WHPX backend specifically requires the disabled Windows Hypervisor Platform feature ([QEMU WHPX prerequisites](https://www.qemu.org/docs/master/system/whpx.html)). On this host (`Windows 11 Pro for Workstations`, x64 build 26300), `WindowsSandbox.exe`, `vmconnect.exe` and `vmms.exe` are absent; Sandbox servicing manifests exist under WinSxS but do not mean the feature is enabled. `vmcompute`, `hvhost` and HNS are running and `hcsdiag.exe` is present; its read-only `list` returned no workloads. QEMU `11.1.0` exists at `C:\Program Files\qemu\qemu-system-x86_64.exe` outside PATH (SHA-256 `47D57A6072E0BB3BD98F87926EB129EB1736DFE818C67B3B81EF7CE4EDD0B3CD`), but `Get-AuthenticodeSignature` reports `UnknownError` because its Universität Mannheim signer certificate expired in 2023; no upstream/package digest attests the installed tree. No ISO/VHDX/QCOW2/IMG guest candidate was found in the current user's standard C:/D: Desktop, Downloads, Documents or standard VM image locations. QEMU was not launched. Docker/Podman, VirtualBox and VMware commands were not found. No feature enablement, elevation, or VM launch was attempted. Therefore no qualified disposable Windows boundary is available in the current configuration. A future worker qualification must use a copied and hashed pinned snapshot, no writable host shares, networking disabled, bounded brokered input/output, whole-worker timeout/cancel teardown, and positive/negative controls for AAP+ARP-readable host sentinels, staged reads, write denial, stale pins, descendants, output caps, crash cleanup, and the exact pinned Yosys/Slang actions. A Sandbox guest alone is not a drop-in persistent `slang-server` broker. Source gates remain **Blocked**.

### Fresh startup inventory and partial-DACL cancellation (2026-11-14)

The current per-user profile at `%LOCALAPPDATA%\CircuitWeaveStudio\external-tools.local.json` loaded successfully: 5 executable pins, 4 tool-limit entries, 12 installation declarations, 4 downloader metadata records, and no startup setup problem. The declarations came from the primary `CircuitWeave ExTool\installation-report.json`; downloader records came from `CircuitWeave_External_Tools_Downloader\downloaded\download-report.json` (`circuitweave.external-download-report/v1`). They remain untrusted inventory metadata and do not authorize execution. `ToolProviders.Smoke --validate-profile` confirmed the GTKWave executable/runtime set and the Yosys executable/eight-DLL set match their current SHA-256 pins. A separate read-only hash comparison confirmed all five configured executable pins match current files. Version metadata and process checks were made separately: pinned slang-server `--version` passed twice in AppContainer (`0.3.1+2ad996f`), and the exact profile Yosys binary passed `-V` twice through fresh install/source leases (`0.70+368`); Yosys source and injected script/plugin/Tcl/Python actions remained blocked. These version queries do not prove source isolation.

Extended `WindowsAppContainerReadOnlyTreeLease`'s test-only barrier to cancel immediately after the first file DACL is changed. The native `--stage-mutation-appcontainer` suite passed this negative control: cancellation aborted before directory ACL application, pinned bytes remained readable, and the host deleted the partial-ACL temporary tree. This is a controlled private-temp cancellation result, not a runner crash/forced-termination cleanup qualification. `EXT01.Lsp` scripted contracts also passed. Release build succeeded with four existing CA1416 warnings and no errors. Source gates remain **Blocked** because the AppContainer outside-read differential is unchanged.

Re-ran the ambient outside-read differential with the synthetic native helper copied under its required `slang-server.exe` filename: a host positive control and the production-shared one-shot AppContainer both read one byte from `%WINDIR%\win.ini` (the fixture printed error codes only), while stage write, child creation and loopback remained denied. An initial invocation using the helper's `appcontainer-probe.exe` name was blocked before launch by the exact runner filename check; the correctly named test fixture passed. This reproduces the filesystem blocker, not an actual Slang include read.

Rechecked the prior `%TEMP%\cw-ext01-handle-acl-20261114` fixture directory: it contains only `appcontainer-probe.exe` and `slang-server.exe` (331,264 bytes each), with no live process using the directory. Recursive removal of this verified task-specific temp directory was rejected by automatic policy review (`blocked by policy`); these two generated fixtures remain. No alternate deletion path was attempted.

### WinUI release-target inspection and keyed evidence lists (2026-11-14)

The repository has two WinUI directories. `CircuitWeave.Studio.WinUI.slnx`, `eng/run-winui.ps1`, CI and EXT15 packaging use `src/CircuitWeave.Studio.WinUI`; `src/Studio.WinUI2` is a second project directory and is not the EXT15 target. Earlier interactive inspection used the latter, so it did not verify the packaged app.

The release target's `WorkbenchContent` had two `REACTOR_DSL_001` warnings on retire-trace events and verification stages. Both lists in the release target and the parallel `Studio.WinUI2` tree now assign stable composite keys (sequence/stage plus index, preserving duplicate rows). A current build of the release target succeeded with zero Reactor warnings; five existing nullable warnings remain (two in waveform viewer, two in physical projection, one in `WorkbenchSidePanels.cs`). The full EXT15 archive below was built from this corrected release target.

The packaged 0.1.6 candidate was installed per-user, launched interactively, and showed the loaded producer project as Read-only / `STRUCTURAL ONLY — NOT VERIFIED`, with `Proof NOT RUN` and `NO HARDWARE PROOF`; no EDA tool action was invoked. It was then uninstalled via the EXT15 CLI, and the version directory was absent. This confirms candidate launch and cleanup on this host, not first-run behavior, a11y, signing, publisher authenticity, production WebView2 qualification or CI.

The separately built `src/Studio.WinUI2` app was also opened during an earlier inspection and locked its apphost during rebuild (`MSB3027`). Its source was compiled with `UseAppHost=false`; that output was not the package under inspection. No producer or HybridCPU files changed.

### Downloader report state in packaged inventory (2026-11-14)

On packaged 0.1.6 the Tool inventory screenshot showed a blank optional downloader-report path and no report loaded, while the startup banner said `0 untrusted download records`. That conflated absence with a successfully read empty report. Added `ExternalDownloadReportState` (`NotFound`, `Loaded`, `Blocked`) to startup settings and changed both WinUI panels to report the state accurately. Provider smoke now separately checks populated, valid-empty, absent and malformed reports; absent/malformed optional metadata leaves the primary setup profile available.

`ToolProviders.Smoke` built clean and passed 117 assertions. Release WinUI built with zero Reactor warnings; five unrelated nullable warnings remain. A fresh EXT15 0.1.7 archive with 566 files verified (SHA-256 `F53418584CAC5F6AAAB3E57C0E7D406D387B3A1BFF76C69E304EB82F7EE7405B`), installed, passed the 4-second process-only launch smoke, and was uninstalled. The app window opened, but a fresh visual verification of the corrected inventory banner did not complete because CUA could not activate/click the target control; do not claim the new text was visually observed. Version directory was confirmed absent after uninstall. This unsigned candidate and local launch do not qualify a release or establish CI.

Follow-up UX copy now calls the setup action “download and install selected tools” and describes profile settings without developer script paths. A fresh EXT15 0.1.8 archive containing these strings verified 566 files (SHA-256 `F1FE78AEE1AF5841992CDEE8830BD55CA337D316A38324F2C03FC04814D69752`); install, 4-second process launch smoke and uninstall passed, with the version directory absent. The corrected banner itself was still not reached in the packaged UI. Current machine startup/profile validators passed: 5 pins, 12 install declarations, 4 adjacent download records, GTKWave executable/runtime and Yosys executable/eight DLL pins. No EDA executable was invoked during validation.

### Profile generator fixtures (2026-11-14)

Added `eng/external-tools/Test-ExternalToolProfile.ps1`. It creates a minimal install report and copies inert Windows system PE files; it never executes an EDA tool. The first run exposed a strict-mode bug when optional tool declarations are absent. `New-ExternalToolProfile.ps1` now skips absent report properties safely. The rerun passed positive checks for the partial report, executable pins, GTKWave apphost/direct DLL map and Yosys executable/eight DLL map; six refusal cases (malformed EXE/DLL, wrong-architecture EXE/DLL, PE executable mislabeled as DLL, missing Yosys runtime DLL) all preserved the prior profile bytes. Command: `pwsh -NoProfile -ExecutionPolicy Bypass -File .\eng\external-tools\Test-ExternalToolProfile.ps1` — PASS, exit 0. This validates profile generation and atomic preservation only; it does not qualify tool isolation or release signing.

### Directory handle object-type race (2026-11-14)

Independent review found that opening an expected directory with `FILE_LIST_DIRECTORY` may also open an ordinary file because that access bit overlaps `FILE_READ_DATA`; the lease previously rejected reparse handles but did not validate `FILE_ATTRIBUTE_DIRECTORY`. Hardened `RequireHandleType` to require directory handles to be directories and file handles to be non-directories. Added a barrier regression that replaces an expected empty child directory with a same-volume hardlink to an outside sentinel after enumeration. The hardlink positive control succeeded; the test requires the specific wrong-object-type refusal and asserts the pre-ACL barrier was never reached. Independently sampled sentinel DACL SDDL/bytes remained unchanged.

`EXT01.Lsp` Release build passed (0 errors; 4 existing CA1416 warnings). The full `--stage-mutation-appcontainer` probe passed the scripted EXT01 suite and its prior hardlink/junction, cancellation, limit, stale and AppContainer controls plus the new object-type case. The current profile-pinned Yosys binary (`D97C400B77E048B1EC4578FAFFED4C6D40C33BEFB2AAE30AD82AF85F635ADF41`) passed the shared-lease `-V` action and source/hook/DLL/PE/name/cancellation refusal matrix. These results do not resolve the ambient outside-read differential: ST-EXT-01/02 source execution remains **Blocked**.

### Formal report incomplete-terminal regression (2026-11-14)

EXT06 now blocks SBY captures whose root `status` lacks exactly one matching `DONE` record in `logfile.txt`; missing and duplicate records have separate diagnostics. This prevents a truncated PASS log from being classified `Unqualified`. The Release smoke passed all 62 native-format fixture/capture cases after synchronizing its watcher assertion with the typed stale completion API. Authoritative WinUI Release x64 build passed with 0 warnings/errors. No EDA executable ran; native PASS remains unqualified without producer-owned independent scope.

### Current CSR producer publication import (2026-11-14)

Extended the Studio-side `EXT08.ProducerBundleProbe` with an explicit `--csr-candidate` mode after the AddWord-only probe rejected the current local producer CSR project ID. The current CSR manifest hash is `53A5D7ECCBD2ECE1353C94A36BD168F278E900A94C1EEF50E037712FF12EE1D3`; Studio imported and validated all 14 artifact lengths/digests, 35 source mappings, published MLIR/RTL/vectors/testbench/log receipt references, 105,808 source/simulated vectors, and the candidate's `StructuralOnly` label. The probe tampered a copied HWIR artifact and confirmed fail-closed import; trust remained `StructuralOnly`, formal/build verification was not promoted. The prior AddWord pinned-Golden probe passed unchanged. Neither producer source nor EDA programs were modified/launched.

Observed limit: CSR receipt's `hwirArtifactSha256` differs from the exported `hwir-preview.json` digest; Studio does not claim that the receipt binds the exported preview. Receipt CIRCT/Icarus identity fields are metadata, not independently verified binary pins. Producer checkout has no `.git`, so source revision and CI remain unverified.

Added the workbench's read-only CSR receipt panel. The loader now parses the
exact CSR receipt schema from the private, digest-checked import copy before
cleanup and retains only bounded projection values; the WinUI panel never
rereads mutable original paths. The view binds seven declared output digests
to inspected MLIR, RTL, vector, testbench and log artifacts; the HWIR mismatch
is surfaced. It labels the receipt StructuralOnly, Formal NotRun and all tool
version/executable identity strings as producer-reported. A malformed receipt
does not reject an otherwise valid workspace, but the CSR view is unavailable
with a diagnostic. No producer or EDA files/processes were touched.

Fresh checks: authoritative WinUI Release x64 build passed with one existing
nullable warning in `WorkbenchSidePanels.cs` and no errors; full Studio solution Release build passed with three existing
nullable warnings in adjacent files; WorkspaceReload and WorkspaceSecurity
smokes passed. Current producer CSR bundle probe passed, including negative
cases for duplicate/unknown properties, Unicode bidi formatting, invalid counts, trust-raising status,
digest mismatch, wrong project, missing/duplicate artifact links and stale
bytes. A manifest-updated duplicate-key receipt left the generic workspace
loaded but disabled only the CSR view. The assumed
`artifacts\processor-20261114\final\studio.project.json` path did not exist;
current producer directories were enumerated and `golden-publication` is the
available pinned-Golden candidate (its probe passed unchanged). The main x64
Release executable was then launched interactively on the real CSR publication;
the receipt screen was confirmed via accessibility text and screenshot,
including StructuralOnly, Formal NotRun, producer-tool metadata, readable
digest rows and the HWIR mismatch. Packaged EXT15 install/clean-image behavior
and current CI remain unchecked.

CI recheck for this update: the public Studio Actions page returned HTTP 404,
the direct GitHub Actions API endpoint was not accessible through the browser
tool, and `gh` is not installed. Therefore no current run/job conclusion is
available; local Windows builds and smokes are the only fresh evidence.

Commands:

```powershell
dotnet build tests\CircuitWeave.Studio.EXT01.Lsp -c Release --no-restore
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp -c Release --no-build --no-restore
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp -c Release --no-build --no-restore -- --stage-mutation-appcontainer "$env:TEMP\cw-stage-race-20261113\job-handle-probe.exe"
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp -c Release --no-build --no-restore -- --appcontainer-file-acl-probe "$env:TEMP\cw-ext01-handle-acl-20261114\slang-server.exe"
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -c Release --no-build --no-restore -- --validate-startup
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -c Release --no-build --no-restore -- --validate-profile "$env:LOCALAPPDATA\CircuitWeaveStudio\external-tools.local.json"
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -c Release --no-build --no-restore
$profilePath = Join-Path $env:LOCALAPPDATA 'CircuitWeaveStudio\external-tools.local.json'
$profile = Get-Content -Raw $profilePath | ConvertFrom-Json
$slang = $profile.tools | Where-Object id -eq 'slang-server'
$yosys = $profile.tools | Where-Object id -eq 'oss-cad-suite'
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp -c Release --no-build --no-restore -- --slang-pinned-version $slang.executable $slang.sha256
dotnet run --project tests\CircuitWeave.Studio.EXT02.YosysInstallation -c Release --no-restore -- $yosys.executable $profile.yosysRuntime.libraryDirectory --blocked
```

## 14 ноября 2026 — повторный startup/inventory и CSR-reader hardening

Проверены обе реальные установки: `C:\Users\Yuriy\Desktop\CircuitWeave ExTool` и отдельная `final`. По свежим SHA-256 все пять executable pins совпадают в профиле с обеими копиями; GTKWave runtime manifest содержит 245 файлов и Yosys identity — executable плюс восемь DLL, все совпадают в обеих установках. Это проверка целостности файлов, не запуск EDA и не квалификация границы.

Генератор installation-report изменён: `binary-archive.sha256` остаётся SHA исходного архива, а `executableSha256` отдельно фиксирует наблюдаемые байты распакованного executable. `python-eda` теперь записывает нормализованные `path`, `executable`, `version`, `executableSha256` при сохранении legacy `python`; версия фактического venv — Python 3.15.2. Офлайн installer unit suite прошёл 7 тестов. Реальные две installation-report копии обновлены только inventory-полями по текущим файлам; бинарники/архивы не менялись. ToolProviders показывает оба digest с явными подписями, что это недоверенные declarations/inventory, не launch pins. ToolProviders smoke прошёл 118 assertions.

Downloader report перепроверен отдельно: три локальных архива совпадают по размеру и SHA с report; Verible download entry сообщает `ConnectionResetError (WinError 10054)` и локального архива нет, а URL — истёкшие signed URLs. Это не опровергает отдельную установленную Verible копию и её профильный pin. Report не считается разрешением.

CSR receipt parser теперь принимает только уже ограниченные байты из приватного import snapshot, проверяет SHA до разбора и отклоняет дубликаты/неизвестные/отсутствующие поля, неверные типы и digest, bidi/invalid surrogate, превышение лимита, stale bytes и отмену. Producer bundle probe после изменений прошёл; malformed optional receipt оставляет обычный workspace доступным и блокирует только CSR view. WorkspaceReload smoke прошёл. Авторитетная WinUI Release x64 сборка прошла без ошибок и с одним существующим CS8602 в `WorkbenchSidePanels.cs:219`. Текущая CSR-кандидатура по-прежнему StructuralOnly/Formal NotRun, HWIR identity mismatch; producer contract, formal qualification и acceptance остаются открытыми.

Новые команды:

```powershell
python -m unittest discover -s tests -v  # из CircuitWeave_External_Tools_Install
 dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke\CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Release --no-restore
 dotnet run --project tests\CircuitWeave.Studio.WorkspaceReload.Smoke\CircuitWeave.Studio.WorkspaceReload.Smoke.csproj -c Release --no-restore
 dotnet run --project tests\CircuitWeave.Studio.EXT08.ProducerBundleProbe\CircuitWeave.Studio.EXT08.ProducerBundleProbe.csproj -c Release --no-restore -- 'C:\Users\Yuriy\Desktop\CircuitWeave-main\artifacts\processor-20261114\csr-access-publication-v2\studio.project.json' --csr-candidate
 dotnet build src\CircuitWeave.Studio.WinUI\CircuitWeave.Studio.WinUI.csproj -c Release --no-restore -p:Platform=x64
```

Slang/Yosys source gates остаются **Blocked**: AppContainer всё ещё читает внешний `%WINDIR%\win.ini` через ambient AAP/ARP ACE. LPAC/restricted-token — только следующий тестовый кандидат, не production boundary; нужны independent negative/positive controls на фактических pinned toolchains, descendants, config/index/hooks, aliases/volumes, network, timeout/cancel/races/crash cleanup. CI status недоступен через текущий endpoint; packaging/clean-image first-run и визуальная проверка новой версии inventory панели остаются открытыми.

### Повторная EXT03 handoff проверка (2026-11-14)

С актуального `%LOCALAPPDATA%\CircuitWeaveStudio\external-tools.local.json` взяты профильный GTKWave executable/runtime directory/version. `CircuitWeave.Studio.EXT03.GtkWaveRuntime` на реальном producer-origin `CircuitWeave ExTool\artifacts\candidate-golden-addword-2026-11-13-p00\trace.vcd` прошёл: 244 direct DLL, identity `1B490668ECB6CBE190A0B2EE3011EC8197446C676BB68F7FA8F5111AF10C6954`, явный handoff `4.0.0-prealpha`, staged SHA совпал, normal close удалил staged файл. Отказ без согласия, неверная версия, изменённая после preview трасса, отмена, modified/added/removed/malformed/wrong-architecture DLL прошли. Ни значения волны, ни RTL equivalence этим не подтверждаются. Подробности в [EXT03](EXT03_Viewers.md).

```powershell
$profile = Get-Content -Raw (Join-Path $env:LOCALAPPDATA 'CircuitWeaveStudio\external-tools.local.json') | ConvertFrom-Json
$gtk = $profile.tools | Where-Object id -eq 'gtkwave'
$lib = $profile.yosysRuntime.libraryDirectory
$trace = 'C:\Users\Yuriy\Desktop\CircuitWeave ExTool\artifacts\candidate-golden-addword-2026-11-13-p00\trace.vcd'
dotnet run --project tests\CircuitWeave.Studio.EXT03.GtkWaveRuntime\CircuitWeave.Studio.EXT03.GtkWaveRuntime.csproj -c Release --no-restore -- $gtk.executable $lib $trace
```

Релизная Studio запущена для интерактивной проверки, но CUA backend не смог сообщить process ID foreground window; переход к inventory через него не состоялся. Обновлённую inventory панель интерактивно не подтверждал.

### Test-only LPAC effective-token check (2026-11-14)

`LpacFileBoundaryProbe` теперь включает token observation на запущенном синтетическом `appcontainer-probe.exe`. Общий test-only verifier получает действительный process token и применяет `AccessCheck` к памяти-only ACL, раздельно выдающей маски AAP и ARP; ожидает `0x6` для обычного AppContainer и `0x4` для LPAC. Свежий Release probe прошёл: обычный token получил обе маски; LPAC — только ARP. Win32 positive/negative controls подтвердили host/обычный AppContainer read AAP-only fixture, LPAC отказ `ERROR_ACCESS_DENIED` на этом файле при доступном staged file, но LPAC по-прежнему открыл `%WINDIR%\win.ini` (explicit ARP ACE). `GetTokenInformation` в этом token probe не перечислил AAP/ARP в обычных или restricted group lists, поэтому результат относится к эффективному synthetic `AccessCheck`, а не к предположению о расположении SID в token groups. Никакого Slang/Yosys executable не запускалось. Это исключает трактовку `PROCESS_CREATION_ALL_APPLICATION_PACKAGES_OPT_OUT` как полного отказа ARP ACL и задаёт следующий test-only вариант исследования; source gates остаются **Blocked**.

Проверки после изменения общего ToolProviders verifier: EXT01 Release `--lpac-file-probe` прошёл scripted suite и live synthetic token/file matrix; ToolProviders smoke — 118 assertions; WinUI Release x64 build — 0 errors/0 warnings (incremental build).

### Restricted-SID candidate rejection (2026-11-14)

Расширенная `--lpac-file-probe` временно получает token действительного приостановленного LPAC child и проверяет candidate без запуска EDA: `CreateRestrictedToken` с package SID в `SidsToRestrict` вернул Win32 87 и для LPAC token, и для host token. `SidsToDisable=ALL_RESTRICTED_APPLICATION_PACKAGES` создал token, но реальная файл-матрица осталась: AAP-only `ERROR_ACCESS_DENIED`, ARP-only разрешён, `win.ini` разрешён, staged read разрешён. Отдельный ordinary restricted-token probe с synthetic SID разрешал только SID-authorized scratch file, но denied `win.ini`, `ntdll.dll`, Windows/system listing и KnownDll opens — generic restriction блокирует и OS runtime closure. Все эти проверки — token impersonation, не child-process isolation. Из них не следует production boundary; ST-EXT-01/02 gates остаются **Blocked**.

Команды:

```powershell
$fixture = Join-Path $env:TEMP 'cw-ext01-handle-acl-20261114\appcontainer-probe.exe'
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp\CircuitWeave.Studio.EXT01.Lsp.csproj -c Release --no-restore -- --lpac-file-probe $fixture
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp\CircuitWeave.Studio.EXT01.Lsp.csproj -c Release --no-build --no-restore -- --restricted-token-probe
```

### Полный повтор после restricted-token эксперимента (2026-11-14)

После добавления test-only token observer собран полный WinUI Release x64: 0 ошибок, одно существующее CS8602 в `WorkbenchSidePanels.cs:219`. EXT01 `--lpac-file-probe` прошёл весь scripted suite и свежие host/AppContainer/LPAC/file-open/token-derivation сценарии. ToolProviders smoke прошёл 118 assertions. Реальный pinned slang-server `--version` probe прошёл два запуска, unsafe action отказал. Текущий pinned Yosys прошёл `-V` дважды через 9-file bounded lease; source action и script/plugin/Tcl/Python/inline hook injection отказаны до HDL. Это повторяет shared runner regression matrix, но не меняет вывод о filesystem boundary: LPAC still reads `win.ini`, source actions remain **Blocked**. Yosys live suite вывел одно существующее CA1416 предупреждение.

```powershell
dotnet build src\CircuitWeave.Studio.WinUI\CircuitWeave.Studio.WinUI.csproj -c Release --no-restore -p:Platform=x64
$fixture = Join-Path $env:TEMP 'cw-ext01-handle-acl-20261114\appcontainer-probe.exe'
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp\CircuitWeave.Studio.EXT01.Lsp.csproj -c Release --no-restore -- --lpac-file-probe $fixture
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke\CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Release --no-restore
$profile = Get-Content -Raw (Join-Path $env:LOCALAPPDATA 'CircuitWeaveStudio\external-tools.local.json') | ConvertFrom-Json
$slang = $profile.tools | Where-Object id -eq 'slang-server'
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp\CircuitWeave.Studio.EXT01.Lsp.csproj -c Release --no-build --no-restore -- --slang-pinned-version $slang.executable $slang.sha256
$yosys = $profile.tools | Where-Object id -eq 'oss-cad-suite'
dotnet run --project tests\CircuitWeave.Studio.EXT02.YosysInstallation\CircuitWeave.Studio.EXT02.YosysInstallation.csproj -c Release --no-restore -- $yosys.executable $profile.yosysRuntime.libraryDirectory --blocked
```

Дополнил проверку ACE после токен-пробы: текущий `%WINDIR%\win.ini` наследует ReadAndExecute для `BUILTIN\Пользователи`, `ALL_APPLICATION_PACKAGES` и `ALL_RESTRICTED_APPLICATION_PACKAGES`; ACL scratch fixtures создаются отдельно в test-only temp tree. После успешного повторного probe каталогов `cw-lpac-file-probe-*` в TEMP не осталось.

### Pinned Slang process startup under restricted tokens (2026-11-14)

Version-only `CreateProcessAsUser` checks used the current profile path/SHA (fresh hash matched). Full-token control loaded `slang-server.exe`, `ntdll`, and the Windows runtime set, then exited 0. Random-SID-only restricted token exited `0xC0000022` before DLL load. Restricted Code and Restricted Code+Interactive variants kept `win.ini` denied but exited `0xC0000142`; Restricted Code allowed KnownDll section checks but did not make the process start. The variant that also included `BUILTIN\Users` read `win.ini`, Windows/system directories and registry, loaded `ntdll`, `kernel32` and `KernelBase`, then still exited `0xC0000142`. Each probe had a 10-second limit, exited, and cleaned its temp copies; no slang-server process or `cw-restricted-probe-*` tree remained. These tests are headless token research, not AppContainer, not an approved producer action, and did not open RTL; generic restricted-token launch remains rejected as a production boundary.

```powershell
$profile = Get-Content -Raw (Join-Path $env:LOCALAPPDATA 'CircuitWeaveStudio\external-tools.local.json') | ConvertFrom-Json
$slang = $profile.tools | Where-Object id -eq 'slang-server'
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp\CircuitWeave.Studio.EXT01.Lsp.csproj -c Release --no-build --no-restore -- --restricted-token-control-probe $slang.executable $slang.sha256
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp\CircuitWeave.Studio.EXT01.Lsp.csproj -c Release --no-build --no-restore -- --restricted-token-process-probe $slang.executable $slang.sha256
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp\CircuitWeave.Studio.EXT01.Lsp.csproj -c Release --no-build --no-restore -- --restricted-token-code-probe $slang.executable $slang.sha256
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp\CircuitWeave.Studio.EXT01.Lsp.csproj -c Release --no-build --no-restore -- --restricted-token-interactive-probe $slang.executable $slang.sha256
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp\CircuitWeave.Studio.EXT01.Lsp.csproj -c Release --no-build --no-restore -- --restricted-token-users-probe $slang.executable $slang.sha256
```

### VM boundary readiness and lifecycle gap (2026-11-14)

Повторная read-only проверка подтвердила `HypervisorPresent=True` и WSL Ubuntu. `Get-WindowsOptionalFeature -Online` для Containers-DisposableClientVM, Hyper-V, HypervisorPlatform, VirtualMachinePlatform и Containers в текущем процессе требует elevation, поэтому их состояние сейчас не подтверждено. WindowsSandbox.exe отсутствует; `vmcompute.exe` имеет Valid подпись Microsoft. Найденный QEMU 11.1.0 вне PATH имеет Authenticode `UnknownError`; подходящего ISO/VHD/VHDX/QCOW2 образа в проверенных Downloads, Studio и producer каталогах нет. Не запускались QEMU/VM, не менялись компоненты, не выполнялись elevation/download.

Кодовый аудит общего `WindowsPinnedToolAppContainer.RunAsync` выявил незакрытый lifecycle сценарий: очистка private install/stage и удаление временного AppContainer profile выполняются в `finally`, но аварийное завершение host обходит этот блок. Безопасный следующий test-only шаг — synthetic abrupt-termination/recovery probe с точками после создания stage/profile, после resume child и после его exit; проверять только inert helper или pinned `--version`, owner-marked resources, исчезновение child/job, удерживаемые handle, foreign/malformed markers, сохранность несвязанных ресурсов и идемпотентное повторное восстановление. Автоматический cleanup по одному имени prefix недопустим; нужен проверяемый ownership marker и доказательство отсутствия живого владельца. Это исследование не меняет source gates: LPAC по-прежнему читает `%WINDIR%\\win.ini`, поэтому Slang/Yosys source execution остаётся **Blocked**.

### Historical suspended-child discovery before atomic job assignment (2026-11-14)

Before `PROC_THREAD_ATTRIBUTE_JOB_LIST` was added, two old `cw-tool-bin-*` trees in `%TEMP%` contained identical synthetic `job-memory-limit-probe.exe` images. Restart Manager mapped them to PIDs 6112/28592, both running the fixture's `--allocate 134217728` command with a single suspended thread and no live parent. This exposed that `RunOneShotAsync` could leave a suspended process behind when token verification or job creation failed before `jobHandle` existed. Cleanup now terminates the job when available or directly terminates the process handle otherwise, waits for exit and retries direct termination if needed. A test-only injected failure immediately after process creation confirms the child exits and the exact runner install directory captured by the test hook is absent. EXT01 `--job-memory-appcontainer` passed its host-positive/AppContainer-limit/cancellation checks and the post-create/pre-verification failure control. Exact stale test fixtures were removed after verifying path, owner, content/hash, exclusive handle access and no live process. No orphan helper, Slang or Yosys process or runner install tree remains.

This covers an exception path inside a live runner. It does not provide automatic recovery after abrupt host/system termination or profile recovery; those still require a durable owner journal and independent multi-instance/lifecycle tests. Source execution stays **Blocked**.

### WinUI captured-source preview null guard (2026-11-14)

Уточнён nullable guard для `CapturedSourceTexts.TryGetValue`: preview теперь явно отказывает и при отсутствующем словаре/key, и при nullable value, прежде чем читать текст. Это устранило подтверждённый CS8602 в `WorkbenchSidePanels.cs:219`; свежая команда `dotnet build src\CircuitWeave.Studio.WinUI\CircuitWeave.Studio.WinUI.csproj -c Release --no-restore -p:Platform=x64 --nologo -v quiet` завершилась с 0 предупреждений и 0 ошибок.

### EXT08 CrossProbe current Windows build and smoke (2026-11-14)

Подтверждённый SDK `11.0.100` совпадает с `global.json`. Release-команда `dotnet build tests\CircuitWeave.Studio.EXT08.CrossProbe\CircuitWeave.Studio.EXT08.CrossProbe.csproj -c Release --no-restore --nologo -v minimal` завершилась с 0 предупреждений/ошибок. `dotnet run --project tests\CircuitWeave.Studio.EXT08.CrossProbe\CircuitWeave.Studio.EXT08.CrossProbe.csproj -c Release --no-build --no-restore` прошёл 40 positive/negative checks: реальный локальный UTF-8 source и независимый SHA, trusted checkout/HEAD, ambiguity/stale/collision refusal, enumeration bounds и cancellation. EDA не запускались. Запись в EXT08 о недоступном SDK относится к прошлому audit container; CI остаётся неподтверждённым, producer-authenticated source→waveform relation отсутствует.

### Atomic Job Object assignment and forced-host-termination probe (2026-11-14)

`WindowsSlangAppContainerRunner` now configures its kill-on-close job before `CreateProcessW`, adds its handle to the `PROC_THREAD_ATTRIBUTE_JOB_LIST`, and verifies `IsProcessInJob` before token checks/resume. Official refs: [UpdateProcThreadAttribute](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-updateprocthreadattribute), [Job Objects](https://learn.microsoft.com/en-us/windows/win32/procthread/job-objects), [Microsoft direct-job creation guidance](https://devblogs.microsoft.com/oldnewthing/20230209-00/?p=107812).

EXT01 Release build passed (four existing CA1416 warnings, no errors). `--job-memory-appcontainer` passed host-positive memory allocation, AppContainer 64MiB limit, invalid limits, injected post-create/pre-verification failure, cancellation and new parent-host termination scenario. A dedicated worker recorded exact install/private-stage/profile names and child PID after the production `IsProcessInJob` check; supervisor observed a child thread suspended, killed only the runner host, then observed the child exit under Job Object `KILL_ON_JOB_CLOSE`. Test-only exact cleanup removed those three resource trees/profile and preserved an unrelated temp sentinel. LPAC runtime differential also passed under the new attribute list and reproduced the known `%WINDIR%\\win.ini` ARP read. Pinned Slang `--version` passed twice; pinned Yosys `--blocked` passed version, injection, identity, missing/malformed runtime and cancellation controls. ToolProviders smoke passed 118 assertions; WinUI Release x64 built with 0 warnings/0 errors. No native EDA source action ran.

This confirms child lifetime on abrupt runner-host termination for this host and test helper, not product recovery. Temporary files and AppContainer profile are manually reaped by the harness using exact recorded values; production has no durable owner journal/startup reaper. Source gates remain **Blocked**.

### Crash-recovery ownership boundary review (2026-11-14)

Reviewed the current runner ownership paths before implementing recovery. In the one-shot Slang/version, Verible and Yosys paths, `launch.WorkingDirectory` is a caller-owned source snapshot; the runner validates its temporary location and copies the declared manifest into a separate private stage. A recovery journal must never recursively delete the caller snapshot. The install copy and private stage are runner-owned; the AppContainer profile is an exact named resource. Slang's duplex runner currently applies a lease directly to the caller-owned stage, but its source gate is disabled. Keep that path blocked until it uses a separate private copy or an explicit shared owner lifecycle.

A prefix scan of `%TEMP%` is not an ownership proof. A production recovery implementation needs a per-user protected journal with durable intent written before every filesystem/profile creation, exclusive per-run lock while active, owner PID plus process-creation identity, exact generated resource paths/profile, child identity, and bounded content evidence for private trees. Recovery must skip active locks and retain malformed, foreign, linked, or unexpected resources for inspection; remove a record only after all exact cleanup succeeds. The existing crash probe still performs its own manual exact cleanup and is not evidence that product recovery exists. No production recovery code or source-gate status changed in this review.

### Fresh startup-profile and dual-install inventory audit (2026-11-14)

Regenerated profiles to temporary audit outputs from both the primary `CircuitWeave ExTool` installation and its separate `final` copy, without touching the user-local startup profile or launching EDA. Both reports parsed as `circuitweave.install-report/v1`; each installation generated five native-tool pins with matching versions/paths against its own report, a GTKWave identity covering 245 files (EXE plus direct runtime DLLs), and Yosys identity covering its EXE plus eight fixed DLLs. The two copies produced identical GTKWave and Yosys runtime identities. The active LocalAppData profile's five executable paths, versions, SHA-256 pins, report path, execution-limit JSON, and both runtime identities matched a fresh generation from the primary installation. The checked-in profile generator fixture suite passed its minimal-report positive case and nine malformed, wrong-architecture, misnamed-PE, and missing-runtime negatives; rejected regeneration preserved prior fixture bytes. No actual source gate or startup policy was changed. This remains machine-local installation evidence, not CI or clean-image first-run evidence.

### Production AppContainer one-shot recovery journal (2026-11-14)

Added `WindowsAppContainerRunJournal` and wired it into the shared Slang-version/Verible one-shot runner and Yosys runner. Exact planned install/private-stage paths and profile names are durably recorded before creation; the per-run file lock is held `FileShare.None`; child PID and creation time are recorded after job membership verification and before resume. Resources now live below a protected per-user LocalAppData journal root; network-backed roots are refused. Startup settings load and every new one-shot runner attempt replay stale records. Recovery skips active locks, checks child identity/liveness, validates current SID/schema/exact paths, checks expected file/directory subsets for interrupted copies, rejects reparse points, unknown direct entries and wrong entry types, and enforces per-tree byte limits. It does not include caller-owned source stages. Same-SID tampering is not within the ACL guarantee.

EXT01 Release build passed (four existing CA1416 warnings in unrelated test call sites). `--job-memory-appcontainer` passed its scripted suite and native controls: host positive allocation, AppContainer 64MiB limit, invalid limits, injected pre-resume failure, ordinary cleanup refusal before deletion plus retry in the same still-live owner process, cancellation, null/negative-PID journal preservation, active-run lock, unrecorded sentinel preservation, owner death with a suspended child, and owner death after only one of two expected stage files had been copied. Product recovery removed exact profile and runner-owned paths, preserved caller source/unrelated temp sentinels, and passed repeated recovery. No EDA source action ran.

The fresh current pinned Yosys `--blocked` suite passed identity, repeated `-V` through its nine-file journalled tree, source/hook refusal, missing/changed DLL, PE/name and cancellation negatives. Current pinned Verible live lint passed. ToolProviders smoke passed 118 assertions. WinUI Release x64 rebuilt with 0 warnings/0 errors. The local inert native fixture was removed after the run. This closes the tested one-shot recovery lifecycle; independent filesystem-boundary negatives still fail because AppContainer/LPAC reads `%WINDIR%\win.ini`, so Slang/Yosys source gates remain **Blocked**. Clean-image startup and CI remain unverified.

### CSR run-HWIR identity contract follow-up (2026-11-14)

The current primary local startup profile was rechecked against installed files:
all five executable hashes match the actual binaries and installation report;
GTKWave runtime matches 245/245 pinned files and Yosys 9/9. SDK 11.0.100 is
selected by `global.json` and is present. A separate CSR bundle identity gap was
fixed across the permitted producer contract and Studio reader: `studio
publish-csr-access` now includes the exact canonical run-HWIR bytes as pinned
`csr-access-run-hwir`; Studio verifies the receipt digest against those bytes
and displays the distinct preview digest. The rebuilt producer CLI published
the existing candidate into TEMP (candidateOnly; no EDA launched), creating a
15-artifact manifest. EXT08 passed the new publication and the legacy
14-artifact publication; receipt digest and preview tamper negatives refused,
trust stayed StructuralOnly/Formal NotRun. ToolProviders smoke passed 118
assertions; WinUI Release x64 build passed with 0 warnings/errors. Producer
revision/CI and interactive clean-image first-run remain unverified.
WinUI interaction follow-up: the rebuilt x64 app opened the newly generated TEMP manifest. In the single selected window, CSR receipt displayed separate producer run-HWIR and Studio preview SHA-256 values and the explicit “Receipt matches the separately published candidate run-HWIR bytes. The Studio preview is a separate serialization.” status. `StructuralOnly` / `Formal NotRun` remained visible. This was a targeted UI check, not a clean-image/first-run accessibility review.

CI recheck (2026-11-14): unauthenticated GitHub Actions REST requests for the documented `yuriyyak23/CircuitWeave-Studio` and `yuriyyak23/CircuitWeave` repository paths returned HTTP 404. This does not establish whether repositories are private, renamed, or unavailable; no current CI run evidence could be verified.

### First-run setup guidance follow-up (2026-11-14)

Startup guidance now uses the loaded installation-report path to target the matching ExTool root. If the report contains binary declarations, Studio tells the user to hash/pin that installation's files and conditionally notes that reinstall is unnecessary only if those files exist and the user selected that installation. If no binary declarations are loaded, the explicit install command includes `-Destination` for that report's root (or the dynamic Desktop fallback); setup scripts are never invoked by Studio. The report remains an untrusted hint, not launch permission.

ToolProviders smoke passed 119 positive/negative assertions, including local path escaping and a non-default report root; WinUI Release `win-x64` build passed with 0 warnings and 0 errors. This is code/test evidence, not interactive clean-image first-run or accessibility evidence. Startup inventory/clean-image behavior remains an open follow-up, and Slang/Yosys source execution remains **Blocked** on independent filesystem-boundary negatives.

### GTKWave manifest-bound runtime rerun (2026-11-14)

Revalidated the current profile-pinned GTKWave runtime with the producer's `dispatch-addiw-publication-v1` `windows-candidate-waveform`: the 16,632,544-byte VCD SHA-256 matches its manifest (`E3346DBC7E9CA76F12E0FCCF2F597110C55234C48E383036123533AAC14F5427`). EXT03 GTKWave runtime/handoff probe passed against the real pinned executable and 244 direct DLLs, including actual `--version`, stale trace, cancel/no orphan viewer, wrong-version/no-consent, approved staged-file SHA and normal cleanup, malformed/wrong-architecture DLL, changed/added/removed DLL and cancellation cases. No EDA or project hooks ran; the viewer was closed by the harness. Interactive WinUI follow-through was attempted but the computer-use API failed twice with `foreground window did not report a process id`; no UI action was taken. Native probe does not replace interactive WinUI evidence or prove trace semantics/RTL. See [EXT03 viewer log](EXT03_Viewers.md).

The lifecycle audit found four older `%TEMP%\cw-gtkwave-home-*` directories (dated Nov 13); two still contain staged VCD files and all four contain GTKWave cache DB files. No live GTKWave/waveform viewer process was found. At discovery time the prior cleanup removed only an empty home and did not prove descendant quiescence. Those old dirs were preserved because no per-run owner journal ties them to completed invocations. The next subsection records the current fix and remaining same-SID race limit; see [EXT03 viewer log](EXT03_Viewers.md).

### GTKWave job-bound cleanup implementation (2026-11-14)

Replaced the viewer's `Process.Start` path with suspended native process creation, atomic `PROC_THREAD_ATTRIBUTE_JOB_LIST` membership, kill-on-close, a 16-process cap and explicit inherited-handle allowlist. Cleanup waits for zero active job members, drains output with a fixed deadline, deletes only the exact run home after no-reparse and 4,096-entry / depth-32 / 64-MiB / 5-second caps, and preserves files if job quiescence is uncertain. Release runtime harness passed on the current primary 244-DLL GTKWave pin with manifest-bound `dispatch-addiw-publication-v1` waveform SHA; synthetic controls passed root-exits-with-child/held file+stdout, reparse sentinel refusal, foreign-directory preservation, held-cache retry, over-depth refusal, cancellation, timeout, process-limit overflow and output-overflow root+child termination before cleanup. ToolProviders smoke passed 119 assertions; Release `win-x64` WinUI build passed 0 warnings/0 errors. Four historical Nov 13 temp homes were not touched. Residual: cleanup is path-based and does not claim resistance to a concurrent same-SID reparse replacement; interactive WinUI click-through remains unverified due the computer-use input API error. Details and exact commands are in [EXT03 viewer log](EXT03_Viewers.md).

### Fresh pinned source-gate controls (2026-11-14)

Rechecked the current primary installation and reran the focused live controls. The pinned Yosys `--blocked` harness passed: all nine runtime hashes/version were revalidated, approved source action and hook injection were refused before HDL execution, and the only real Yosys action was `-V` through the bounded install-tree lease. The Slang `--slang-uri-probe` scripted contract suite passed, but its live assertion failed: the real server did not publish diagnostics for `C:/Windows/win.ini`; the Studio receipt was `Blocked` with zero locations. This does not distinguish an effective outside-read denial from incomplete server indexing and therefore is **inconclusive**, not a boundary pass. Historical MXC/AppContainer observations of outside-file reads remain relevant; source execution stays **Blocked**. Independent boundary review likewise found unresolved aliases, races, changing volumes, config/index/hooks, descendants and network behavior. EXT01 build succeeded with four existing CA1416 warnings; Yosys harness succeeded with one CA1416 warning. No source HDL, hooks or design actions were run.

Follow-up probe attempt: the production `SlangLiveWorkspace.OpenAsync` and `WindowsSlangAppContainerRunner` reject the session before process creation, which confirms fail-closed behavior but does not supply filesystem-boundary evidence. The earlier temporary bypass experiment was discarded. A separately reviewed `#if DEBUG`, internal-only test seam was then added: the test assembly bypasses only the product enablement guard, while executable pinning, source snapshot, AppContainer ACL leases, Job Object, and duplex limits use the same broker path. The seam and test-only Boolean branch compile out of Release. Release EXT01 runtime reflection now asserts `RunBoundaryProbeAsync` is absent from the loaded ToolProviders assembly; the assertion and `--slang-blocked` control both passed. Release EXT01 build completed with four CA1416 warnings and 0 errors; independent review confirmed no Release bypass method or Boolean path.

The current profile-pinned Slang executable passed an in-stage include positive control through that Debug test seam and returned the selected definition. An otherwise equivalent absolute include of an unselected synthetic header beside the caller's source returned `Access is denied` and `unknown module 'leaf'`, with no definition; the harness now requires the explicit access-denied diagnostic rather than treating missing navigation as proof. The same denial was observed for a same-volume hardlink name and the file's 8.3 short-name path; these show those tested spellings did not bypass the observed denial. An absolute `C:/Windows/win.ini` include instead caused the client to block an unpinned source URI before returning diagnostics. The probe did not capture a kernel-level file-open result for that system path, so it cannot establish whether the system file was read. Other aliases (including junction/device/UNC), volumes, races, configuration/index/hooks, descendants and network remain open. Slang/Yosys source actions stay **Blocked** until the independent boundary matrix passes. Debug EXT01 build completed with eight CA1416 warnings and 0 errors; the custom-header and system-file runs cleaned their exact temporary fixtures.

Reproduction against the current local profile (Debug-only research command; never a product launch path):

```powershell
$profile = Get-Content -Raw (Join-Path $env:LOCALAPPDATA 'CircuitWeaveStudio\external-tools.local.json') | ConvertFrom-Json
$slang = $profile.tools | Where-Object id -eq 'slang-server'
dotnet build tests\CircuitWeave.Studio.EXT01.Lsp\CircuitWeave.Studio.EXT01.Lsp.csproj -c Debug --no-restore --nologo -v quiet
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp\CircuitWeave.Studio.EXT01.Lsp.csproj -c Debug --no-build --no-restore -- --slang-outside-probe $slang.executable $slang.sha256
```

### ETW and live inventory UI recheck (2026-11-14)

Independent read-only host audit found WPR `FileIO` and the Kernel-File provider installed, with FileCreate/Read/OperationEnd events available in provider metadata. This shell is not elevated (Administrators is deny-only), WPR was not recording, the Kernel-File Analytic channel is disabled, and Procmon is absent. A bounded `wpr -start FileIO -filemode` attempt returned `Access is denied` (`0x80070005`); no trace was started and no OS-level read-status evidence is available. Kernel event/status correlation remains a possible follow-up only from an elevated WPR session, with Read submission distinguished from OperationEnd completion.

The built Release WinUI app was launched and its Tool inventory view inspected interactively. The UI showed the explicit warning that installation report paths, versions and archive hashes do not prove executable identity or launch permission; after loading the local profile it displayed `5 local tool pins loaded · inspect a binary before using it · no launch permission.` Downloaded entries were labeled metadata only; the Verible record was shown as an error with zero bytes. This was a targeted review on the existing profile, not a clean-image first-run or accessibility audit. The profile-load UI worked; the separate Read installation report button did not produce an independently observable completion status during this pass.

### Slang outside-include junction alias follow-up (2026-11-14)

Extended the `#if DEBUG` research probe with a directory junction from the synthetic caller tree to a separate synthetic target directory. The probe checks the junction's mount-point tag and exact substitute target before starting Slang; cleanup rechecks the target, removes the junction itself non-recursively, and only then removes the exact fixture files. Against the current profile-pinned `slang-server`, the staged include positive returned the expected definition and the include through the verified outside-stage junction returned an explicit `Access is denied` diagnostic with no definition. The pinned probe also repeated the direct outside include, same-volume hardlink and available 8.3 alias denials. Release EXT01 build succeeded (4 existing CA1416 warnings, 0 errors); Release `--slang-blocked` passed and reflection confirmed the Debug-only seam is absent. The run left no `cw-slang-*` fixture directories or `slang-server` process.

This is evidence only for the tested pinned Slang binary, the explicit path spellings and this run. The earlier claimed device-namespace denial was invalid: the path was inserted into a SystemVerilog string without escaping its backslashes, so it did not test the intended Win32 device path. The corrected spelling and host positive control are recorded below; that Slang probe is inconclusive because the server reports no such file or directory both inside and outside the AppContainer. The C:/Windows/win.ini case remains inconclusive because the client blocked the unpinned URI before diagnostics; no OS-level file-open status was captured. Direct, hardlink, 8.3 and verified junction includes returned explicit Access is denied with an in-stage positive control. Other namespace/reparse spellings, UNC paths, alternate volumes, config/index/hooks, child processes, races, network and cancellation remain open, so Slang/Yosys source execution stays **Blocked**. Debug build passed with six existing CA1416 warnings; Release build passed with four, and --slang-blocked confirmed the Debug seam is omitted and the production path refuses execution. Probe fixtures and the Slang process were absent after cleanup.

### Correctly quoted Slang device-namespace include recheck (2026-11-14)

Fixed the Debug-only probe helper to escape SystemVerilog string backslashes and repeated the live check against the current profile-pinned Slang executable. The host successfully opened the exact \\?\C:\...outside.svh fixture (positive path-existence control). However, the pinned Slang server returned no such file or directory for the corrected device-path include both through the test-only unconfined host runner and through the AppContainer runner. Therefore the server's own path handling cannot serve as a positive outside-read control for this alias, and neither result proves a sandbox denial. Direct, same-volume hardlink, available 8.3 alias, and verified directory-junction controls still returned explicit access-denied diagnostics with the selected in-stage include positive. The URI-probe system-file result remains client-blocked/inconclusive. Debug build passed with six existing CA1416 warnings and zero errors; Release built with four warnings and zero errors, and --slang-blocked confirmed the test seam is absent and production sessions refuse before execution. All synthetic fixtures and Slang processes were absent after cleanup. This correction supersedes the earlier device-path interpretation; source execution remains **Blocked**.

### Recheck of the CSR workspace currently opened by Studio (2026-11-14)

The app's currently loaded manifest remains `CircuitWeave-main\artifacts\processor-20261114\csr-access-publication-v2\studio.project.json` (SHA-256 `53A5D7ECCBD2ECE1353C94A36BD168F278E900A94C1EEF50E037712FF12EE1D3`). It is the documented legacy 14-artifact publication and has no `csr-access-run-hwir` artifact. Fresh `EXT08.ProducerBundleProbe --csr-candidate` and EXT08 CrossProbe runs passed against current workspace code: 14 artifact pins/lengths, 35 source mappings, receipt tamper refusal and all 40 mapping checks passed. The receipt's run-HWIR digest (`46fd0159327a621f1457619828502b36f118bacb57238deb629612c6bd351836`) differs from the preview digest (`6bf1c90e05d7ef5ae70100500e94787e0b33d45bb1a953f816e7b6731f75fbb1`) and cannot be checked against absent run bytes; the loader reports the legacy state and does not claim a match. Separately, the retained TEMP publication `cw-csr-run-hwir-publication-20261114\studio.project.json` (SHA-256 `280D2E240FC03711C48A41E7497C6A51067E8B8FBD9964B7E897D01D6D2C3EB9`) has 15 artifacts including `csr-access-run-hwir`; a fresh probe passed its artifact pins/lengths, receipt binding, preview distinction and tampered-HWIR refusal. Neither workspace establishes source binding to RTL or equivalence; no EDA tool ran during these consumer checks.

### Disposable Windows boundary environment availability (2026-11-14)

Read-only WMI `Win32_OptionalFeature` reports `Containers-DisposableClientVM` and the Hyper-V feature set as disabled (`InstallState=2`); the Windows Sandbox executable is absent. `VirtualMachinePlatform` and `Microsoft-Windows-Subsystem-Linux` are enabled, and WSL lists Ubuntu, but these are not accepted as the production filesystem boundary. QEMU 11.1 is installed, though no Windows guest was located or qualified. `Get-WindowsOptionalFeature` and `DISM /online /Get-FeatureInfo` both require elevation (DISM returned error 740); no Windows component was enabled or changed. A disposable Windows Sandbox/VM test therefore awaits an administrator-enabled feature or a prepared Windows guest image. Until that real boundary exists and the pinned-tool boundary matrix passes, source actions remain **Blocked**.

### Fresh SDK, startup and installation inventory validation (2026-11-14)

Rechecked `global.json` and the installed SDK list: exact SDK `11.0.100` is selected and present (along with `9.0.319`). ToolProviders smoke passed 119 assertions; the current startup validator loaded the AppData profile, 12 install declarations and four downloader metadata records. The profile validator rehashed current GTKWave executable/runtime pins and Yosys executable plus eight DLL pins and confirmed expected Yosys version `0.70+368`. The report validator then passed separately against both `CircuitWeave ExTool\installation-report.json` and `CircuitWeave ExTool\final\installation-report.json` (123 assertions per invocation, including the real declaration and inspected Slang x64 PE/SHA cases). No EDA tool was launched. The smoke suite reports that this Windows account cannot create its dangling symbolic-link fixture; that particular test remains skipped. These checks do not replace interactive clean-image first-run/accessibility review or broader runtime version qualification.

Commands:

```powershell
dotnet --list-sdks
dotnet --version
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke\CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Release --no-restore
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke\CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Release --no-build --no-restore -- --validate-profile (Join-Path $env:LOCALAPPDATA 'CircuitWeaveStudio\external-tools.local.json')
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke\CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Release --no-build --no-restore -- --validate-startup
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke\CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Release --no-build --no-restore -- --installation-report 'C:\Users\Yuriy\Desktop\CircuitWeave ExTool\installation-report.json'
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke\CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Release --no-build --no-restore -- --installation-report 'C:\Users\Yuriy\Desktop\CircuitWeave ExTool\final\installation-report.json'
```

### Inventory first-run empty-path handling (2026-11-14)

The inventory panel's installation-report and local-profile readers previously called `.Trim()` on nullable path state. Added early blank-path messages naming the expected JSON file, before starting asynchronous work, and included `SecurityException` in the handled blocked-read cases. This keeps an unconfigured first-run screen on its explicit setup path instead of throwing from the button handler. The Studio WinUI `Release -r win-x64` build passed with 0 warnings and 0 errors. Interactive confirmation was attempted by opening the rebuilt Release app; the UI automation did not provide an observable transition after the inventory click and then failed with `foreground window did not report a process id`, so this change has compile evidence but no interactive pass. Existing startup smoke already covers missing/stale profile and report states; a clean-image GUI run remains open.

### Release gate and startup recheck (2026-11-14)

Fresh Release `EXT01.Lsp --slang-blocked` passed the scripted EXT01 contract suite and confirmed the Debug-only outside-read probe seam is absent from the Release ToolProviders assembly; approved persistent and direct Slang source sessions still refuse before execution. ToolProviders Release smoke passed 119 assertions (one dangling-symlink fixture skipped because this Windows account cannot create it). `--validate-startup` loaded the current per-user profile, 12 install declarations and four untrusted download records. `--validate-profile` rehashed the configured GTKWave executable/runtime DLLs and Yosys executable/eight fixed DLLs, and loaded the expected GTKWave version; no EDA executable was launched by the validators. This recheck does not alter the boundary result: Slang/Yosys source execution remains **Blocked** pending independent filesystem-boundary negatives and controls.

### Release Studio UI recheck (2026-11-14)

The current Release `win-x64` Studio executable opened and exposed its accessibility tree. It loaded the existing 14-artifact CSR project manifest and showed `STRUCTURAL ONLY`, `NOT RUN`, `SHA-256 ... integrity only`, and `no independently qualified C#↔RTL proof`. This confirms those status labels in the currently loaded project view. Clicking the Waveform viewer navigation failed with `foreground window did not report a process id`; reselecting the returned Studio window and retrying state capture yielded no UI snapshot. No waveform panel transition or GTKWave handoff was observed, so interactive waveform navigation remains unverified. No launch/approval action was taken.

### Fresh EXT02 and WinUI Release verification (2026-11-14)

`dotnet run --project tests\CircuitWeave.Studio.EXT02.Schematic\CircuitWeave.Studio.EXT02.Schematic.csproj -c Release --no-restore` passed geometry and hostile-input controls, stale/cancelled observation startup, and the 1,200-cell bounded graph case (325,614 JSON bytes; 6,009 identities; 106.16 ms observed; 27,648,424 allocated bytes on this run). These timing/allocation figures are a local observation, not a performance guarantee. `dotnet build src\CircuitWeave.Studio.WinUI\CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64 --no-restore --nologo -v quiet` passed with zero warnings and zero errors.

CI availability recheck used the documented upstream URLs: both public Actions pages returned HTTP 404; GitHub REST runs endpoints could not be fetched by the available web client. This cannot determine whether either repository is private, renamed, or unavailable, and supplies no current CI run evidence.

### Formal report capture path-race hardening (2026-11-14)

Windows NativeFormalFileCapture now opens selected reports through an opened handle with FILE_FLAG_OPEN_REPARSE_POINT and read-only sharing; it checks handle type, exactly one hard link and resolved path before and after bounded reads. The Debug-only deterministic hook passed three Windows controls: regular in-root read; competing writer open refused while the handle was live; outside parent junction and outside hardlink substituted after path preflight both refused. EXT06 Debug passed 65 cases plus capture, Release passed 62 and reflection confirmed test hooks absent. WinUI Release win-x64 built successfully to a separate Temp output with two existing nullable warnings in PhysicalReportProjection.cs. Building into the ordinary output path first failed because the open Studio process held its copied EvidenceExplorer DLL; it was left running. No EDA tool ran. This improves the tested Windows file-capture path but does not pin all ancestor handles; Linux remains path-based. Formal trust stays blocked without independent producer scope. Details: [EXT06](EXT06_FormalReports.md).

### Fresh EXT05/EXT06 Release verification (2026-11-14)

The Release `EXT06.FormalReports` standalone suite passed all 62 cases plus explicit file capture, covering SBY/EQY/MCY native-format parsing, contradictory/partial terminal evidence, forged authority, stale digests, unsafe paths, bounded captured text, cancellation, and unscoped PASS remaining Blocked. No EDA tool ran. The Release `EXT05.BusDecode` suite passed its five built-in CSV decoders, VCD/CSV consent and digest binding, stale watcher/disposal, malformed/oversized CSV, timebase and timestamp checks, mapped-signal completeness, same/cross-instance and concurrent replay refusal, alternate-stream/network/UNC/relative path refusal, and cancellation controls. No external decoder executable ran.

### GTKWave recursive runtime pins and loaded modules (2026-11-14)

The real GTKWave handoff exposed a loaded nested SVG pixbuf DLL outside the previous direct `bin`/`lib` snapshot. `GtkWaveRuntimeSnapshot` now captures direct `bin` DLLs and recursively walks `lib` while checking reparse points and resource limits; runtime profile keys retain safe slash-separated relative paths, and startup normalizes them for Windows file availability. A per-user profile was regenerated from the current primary installation and independently validated: 329 runtime DLL pins plus the executable, identity `71E05756EF7B3D42FDC04185F9E0CDE6C04A38981E85F4349CF6288449AAAA61`. Release `EXT03.GtkWaveRuntime` passed the pinned 4.0.0-prealpha viewer handoff for the producer-origin P00 trace, matching staged SHA, close/cleanup, and all negative lifecycle/runtime checks; while open it observed 41 matching pinned suite modules and 61 Windows modules. The fixture now explicitly checks nested DLL capture and stale nested-file refusal. ToolProviders smoke passed 119 assertions; profile and startup validators passed, loading 12 install declarations and four downloader records. This is one process/trace observation, not a complete dependency closure; Windows modules remain OS-provided/unpinned, and other formats/lazy plugin behavior, packaging, and interactive WinUI handoff remain open. No RTL semantics are inferred. Details: [EXT03](EXT03_Viewers.md).

Follow-up format probes: the same approved staging/runtime harness opened WaveCrux source-tree `scalar_basics.fst` (521 bytes, SHA-256 `9DFEFC392DE8A41E2ADD895194B0E609DD478878D7FF429BDBCDC2013B604A7D`) and `vhdl_types.ghw` (2,946 bytes, SHA-256 `76E5212B2BD3B2E3C102E36EC3E2944201E9E458450E03A478401A4D75635DE4`). Both preserved input format and SHA through staging/close; each showed the same 41 pinned suite modules and 61 Windows modules. They are WaveCrux project fixtures, not producer-authenticated CircuitWeave traces or RTL evidence; broader lazy plugin and format coverage remains open.

Fresh EXT03 reparse regression and VCD rerun: the synthetic Release snapshot rejected a nested NTFS junction before following its outside DLL, then accepted the restored original runtime identity; nested-change/stale, add/remove, malformed PE, wrong architecture and cancellation controls passed. The real pinned VCD handoff/staging/cleanup and viewer lifecycle suite passed again. Loaded-module observation still matched 41 suite pins, while Windows `SystemRoot` modules counted 58 on this run (61 on earlier runs), reaffirming that the OS-module count is neither pinned nor stable. A further interactive WinUI attempt returned `null` from `sky.get_window_state` twice after fresh window selection; no click occurred. Interactive handoff remains unverified.

#### Fresh-source GTKWave UI handoff follow-up (2026-11-14)

The later fresh-source interactive run did reach the explicit GTKWave handoff: the selected `windows-candidate-waveform` matched the published manifest SHA-256 `E3346DBC7E9CA76F12E0FCCF2F597110C55234C48E383036123533AAC14F5427` (16,632,544 bytes); runtime recheck captured the pinned 329 DLLs and executable with identity `71E05756EF7B3D42FDC04185F9E0CDE6C04A38981E85F4349CF6288449AAAA61`. GTKWave opened the invocation-staged `waveform.vcd`, and the staged bytes matched the source. The viewer was initially left open for inspection.

While GTKWave remained open, Studio continued to show “Rechecking runtime, version and waveform before approved launch…” with operation controls disabled for more than ten minutes. After GTKWave was closed and Studio was raised, its UI showed `Viewer handoff started` and re-enabled the controls; the exact invocation staging directory had been removed. This confirms cleanup after viewer exit and eventual UI completion, but does not establish whether completion had been delayed or the hidden window had failed to refresh. A newly built Studio process exposed its AX tree, but coordinate input was unavailable, so indexing was not exercised interactively. The standalone Release GTKWave harness completed successfully against the same producer trace and pinned runtime, including its VCD controls. Keep WinUI responsiveness while the viewer remains open and interactive indexing open; do not report the interactive sequence as fully passed.

### Fresh EXT15 0.1.9 local package candidate (2026-11-14)

PowerShell refused the unsigned `eng/packaging/Build-EXT15.ps1` under the current script policy; no bypass or policy change was made. Using the documented dotnet steps and flags directly with restored dependencies, EXT15 Release build passed with zero warnings/errors, its 22-assertion selftest passed, and WinUI self-contained `win-x64` publish completed (existing nullable warnings in waveform viewer and physical projection). The generated 566-file archive passed independent verification: `artifacts/EXT15-0.1.9-local/CircuitWeave-Studio-0.1.9-win-x64.zip`, 267,379,706 bytes, SHA-256 `5527514EC0FA0E54E08467ACAAB4F6856421497F01EC4C5064BBB026BB6AF7E8`. Per-user install, four-second process-only smoke and uninstall passed; the version directory is absent. The artifact and publish tree remain for review. GUI navigation/accessibility and clean-image first run were not verified; unsigned candidate is not release-qualified and there is no new CI result.

### Confirmed pinned-tool outside-include boundary failure (2026-11-14)

Expanded the Debug-only Slang boundary probe and added an opt-in fixed-script Yosys probe. For each exact profile-pinned consumer, the probe created an external synthetic include under a separate Temp root whose directory and file DACL explicitly granted `ALL APPLICATION PACKAGES` ReadAndExecute, verified those ACEs, and used a unique macro marker. Pinned host controls consumed the exact outside header; pinned AppContainer controls also consumed it. The Slang LSP response contained the marker-dependent `leaf` definition; Yosys returned exit 0 with the marker-dependent `$not` netlist cell. Both probes print `CONFIRMED BOUNDARY FAILURE` and exit 2. In-stage include positives still pass; ordinary user-only outside direct/hardlink/8.3/junction negatives still report Access denied. This proves the latter cases do not establish a complete source boundary when outside files carry broad AppContainer ACLs.

The product policies remain unchanged and fail closed: Slang/Yosys source execution is still disabled before launch; the probe bypass is Debug-only for Slang and isolated to an opt-in test executable for Yosys. Both source sessions remain **Blocked**. The live probes use bounded fixed actions, no network, and exact owned temp fixtures; post-run inspection found no matching probe directories or Slang/Yosys processes. This does not qualify config/index/hooks/network/race/descendant/cancellation as a complete matrix; a stronger OS boundary is now the first dependency before those checks. See [EXT01](EXT01_Lsp.md) and [EXT02](EXT02_Schematic.md).

Read-only stronger-boundary availability check on this host: Windows reports `HypervisorPresent=True`, but `WindowsSandbox.exe`, the queried Containers-DisposableClientVM package manifest and the Hyper-V PowerShell module were not present. `Get-WindowsOptionalFeature -Online -FeatureName Containers-DisposableClientVM` could not report feature state without elevation. `wsl.exe` is present but remains research only; it is not accepted as the production boundary. No feature change, elevation request, download or VM launch was made. The stronger-boundary implementation path therefore remains to be selected and qualified.

### Fresh packaging and build recheck (2026-11-14)

After the 0.1.9 package record above, ToolProviders smoke passed 119 assertions (two filesystem-link fixtures skipped because this account cannot create the links). An ordinary in-place WinUI build initially hit sharing violations because the still-open interactive Studio process held its copied Release DLLs; no process was stopped. Rebuilding to a separate TEMP output with `BuildProjectReferences=false` succeeded with zero warnings/errors. This isolated run was a compile recheck only; the package evidence remains the independently verified 0.1.9 archive and its process-only install/smoke/uninstall result.

Re-ran `--validate-startup`, `--validate-profile`, and `--installation-report` against both the primary and `final` installation reports after packaging. Startup again loaded 12 declarations and four download metadata rows; GTKWave executable/runtime pins and Yosys executable/eight DLL pins matched the current files. Both report runs passed 123 assertions, including declared-path and Slang x64 PE/SHA checks; no EDA executable was launched.

### HardwareBridge compiler-side compatibility recheck (2026-11-14)

Read the local compiler TODO and current producer implementation matrix. In the expressly allowed `HybridCPU_Compiler/HardwareBridge` boundary, the standalone self-tests initially failed because the .NET 11.0.0 CoreLib image is 18,233,168 bytes, above the old 16 MiB reference cap. Raised the per-reference cap to 32 MiB while retaining the 64 MiB aggregate capture budget; the test suite now uses a small deterministic opaque image for snapshot hashing, checks empty and over-cap rejection, and separately exercises real CoreLib through the compile-only Companion/CIL fixture. Release self-tests pass; `HardwareBridge.Companion` builds with zero warnings/errors. The MSBuild ImportInventory and EvaluatedProjectGraph temporary fixtures also pass and execute no model targets. Changes are confined to `HardwareBridge`; producer/compiler semantics, CIRCT and evidence authority are unchanged. These results do not complete CW-STUDIO-01–10 or establish C#↔HWIR↔RTL equivalence.

The `SemanticInventory.Tests.ps1` isolated fixture suite also passed. It covered partial/conditional symbols, project-reference source, SDK JSON generator replay, stale generator/source rejection and output-inside-model refusal. Its output deliberately remains `INCOMPLETE/UNQUALIFIED`; this is capture tooling evidence only, not full project closure or elaboration.

### Local-path portability recheck (2026-11-14)

The active packaged WinUI/provider/config/packaging source trees contain no embedded `C:\Users\...` or `/home/...` paths. The 0.1.9 archive's seven text/config/manifest entries were scanned and contained no user-home absolute paths. `eng/Capture-HybridCpuSourceBytes.ps1` no longer assumes the producer's Desktop checkout: `-Project` is now required, canonicalized and checked as an existing `.csproj`; its drift fixture and a fresh read-only capture of 1,135 evaluated Compile items passed (0 missing). The capture output was removed after the check.

Also removed the same Desktop-path dependency from the non-solution `src/Studio.WinUI2` import prototype. It now requires a user-selected existing folder on a local fixed drive, retains create-new and ancestor reparse checks, and enables template editing only for `.cwtemplate.json` on local non-reparse paths, saving new versions. Release build of that separate WinUI2 project passed with one existing nullable warning in `WorkbenchSidePanels.cs`; the actual solution/package target `src/CircuitWeave.Studio.WinUI` built separately with 0 warnings/errors, and ToolProviders smoke passed 119 assertions. Interactive confirmation was unavailable, so the new folder-picker flow is compile-checked but not click-through verified.

Fresh anonymous GitHub Actions REST checks for both configured repositories returned HTTP 404 (`CircuitWeave-Studio` and `CircuitWeave`). This does not establish whether repositories are private, renamed or unavailable; no current upstream CI run can be verified from this host, so CI remains unqualified.

### Read-only Windows isolation runtime recheck (2026-11-14)

`vmcompute` and HNS services are running, but that alone did not prove an available container boundary. Windows optional-feature inventory reports `Containers` and `Containers-DisposableClientVM` disabled; Docker/Podman/containerd/nerdctl/VMware/VirtualBox CLIs are absent; the Windows BaseImages store exists but is empty. `hcsdiag list -raw` could not enumerate compute systems (exit `-2143878885`). No feature was enabled, no image downloaded, and no guest/container started. This host still lacks a qualified Windows disposable boundary for Slang/Yosys source execution.

### Interactive GTKWave project-artifact preview (2026-11-14)

Fresh Studio UI review loaded the producer's `dispatch-addiw-publication-v1` manifest and selected its `windows-candidate-waveform`. The read-only preview summary matched its manifest-bound VCD identity (16,632,544 bytes; SHA-256 `E3346DBC7E9CA76F12E0FCCF2F597110C55234C48E383036123533AAC14F5427`) and displayed `Candidate preview ready · viewer NotRun · RTL verification NotRun`. The project remains structural-only, with no hardware proof. The GTKWave runtime button did not update the UI; the 244-DLL runtime stayed `NotRun`, so no GTKWave handoff was attempted. This fresh UI check verifies candidate selection/preview only. See [EXT03](EXT03_Viewers.md).

### Fresh-source GTKWave runtime and candidate handoff (2026-11-14)

The earlier runtime-button attempt was made in a Studio process whose WinUI assembly predated the current panel source. Built the active WinUI project to a separate TEMP output with project references enabled (Release build succeeded; two nullable warnings remain in `PhysicalReportProjection.cs`) and launched that build without stopping the existing app. After selecting the published waveform and checking its preview, the fresh UI runtime check captured 329 recursive DLL pins plus the executable, identity `71E05756EF7B3D42FDC04185F9E0CDE6C04A38981E85F4349CF6288449AAAA61`. The explicit one-time approval action passed the runtime/version recheck and opened pinned GTKWave 4.0.0-prealpha. Its command line and window title pointed to the staged VCD; the staged 16,632,544 bytes and SHA-256 `E3346DBC7E9CA76F12E0FCCF2F597110C55234C48E383036123533AAC14F5427` matched the manifest artifact. Follow-up confirmed the invocation staging directory was removed after viewer exit and Studio eventually showed a successful handoff status. Studio continues to show `RTL verification NotRun`; no RTL claim follows from the successful byte-bound handoff. See [EXT03](EXT03_Viewers.md).

### GTKWave runtime-boundary wording correction (2026-11-14)

Reviewed UI trust text against the current `GtkWaveRuntimeSnapshot` walker. The previous panel copy still said all nested plugins were excluded even though the runtime now pins `.dll` files recursively under the selected `lib`. Updated both active `src/CircuitWeave.Studio.WinUI` and the separate `src/Studio.WinUI2` prototype: the UI now states executable + top-level `bin` DLLs + recursive selected-`lib` DLLs are pinned, while files resolved from other roots and Windows system DLLs remain unpinned; byte identity does not authenticate the publisher. Release builds of both projects passed with zero errors. Existing warnings: two nullable warnings in `PhysicalReportProjection.cs` for active WinUI, plus `WorkbenchSidePanels.cs:254` in WinUI2. This is wording/accuracy work; it does not expand the measured boundary or qualify full dependency closure. See [EXT03](EXT03_Viewers.md).

### GTKWave boundary wording and smoke rerun (2026-11-14)

After correcting the current runtime scope text, three Release smoke suites passed: WaveformViewers.Smoke (30 positive/negative cases), EXT03.Viewers (26 hermetic cases), and ToolProviders.Smoke (119 assertions). Coverage includes digest-bound preview, consent/argv restrictions, stale waveform and profile refusal, timeout/cancellation, runtime identity/profile validation, startup absence/mismatch behavior, and blocked no-confinement paths. Link fixtures were skipped where account/runner policy disallowed creating links. No EDA binary was launched by these smoke suites. Current docs detail the interactive handoff and retained RTL-unverified state in [EXT03](EXT03_Viewers.md).

### Fresh ST-EXT-00 SDK/profile/report validation (2026-11-14)

Fresh EXT00 Windows baseline rerun passed 27 assertions. The test harness now
classifies unsupported operating systems explicitly and calls Unix permission
APIs only under a Linux guard; this removed four CA1416 warnings without
changing the production contract. Symlink cases were skipped because this
runner cannot create links. The combined active WinUI Release `win-x64` build
after the concurrent nullable-input UX repairs passed with 0 errors and three
existing warnings (two CS8604 in `PhysicalReportProjection.cs`, one
`REACTOR_HOOKS_013` in `WorkbenchContent.cs`). Panels repaired guard blank/null
paths and selections before busy state, disable dependent buttons, and map
`SecurityException` to Blocked across inventory/formal/CSR, Slang, Verible,
Yosys, WaveCrux CSV, and FuseSoC/SystemRDL/PeakRDL read-only flows. Per-panel
TODOs retain interactive click-through/accessibility and ACL denial coverage;
no WinUI was relaunched for this pass, and the portable suites do not exercise
these handlers. No external EDA process was run. Earlier GitHub reruns again
failed before retrievable steps/logs, so CI root cause remains unknown. The
Windows disposable isolation boundary is still unavailable; Slang/Yosys source
execution stays Blocked.


### Interactive published VCD index (2026-11-14)

In the fresh WinUI runtime-check session, the explicit `Index selected VCD` action indexed the manifest-bound `windows-candidate-waveform`. UI text and AX state reported 6 signals, 427,355 transitions, last tick 284,960, timescale `1 s`, and `UNQUALIFIED / NotRun`; six hierarchical signal names under `scalar_immediate_dispatch_golden_tb.dut` were displayed. No GTKWave launch was needed for this read-only step. The full candidate SHA remains `E3346DBC7E9CA76F12E0FCCF2F597110C55234C48E383036123533AAC14F5427`. Release `VcdIndex.Smoke` passed bounded pagination, exact aliases, stale cursor/digest refusal, cancellation, sparse million-event index, memory and malformed-input controls; symlink fixture creation was unavailable and skipped. New `--inspect-signal <path> <exact-name>` mode read this producer VCD's `opcode` signal as two 100-row pages using an advancing cursor; the observed digest matched the manifest. The same command refused `missing.signal` with the expected exact-signal assertion (exit 1). A fresh current-source WinUI session then used `Read VCD signal` for exact signal `scalar_immediate_dispatch_golden_tb.dut.opcode` over ticks 0–284960; the UI reported `100 observed transitions · UNQUALIFIED / NotRun`. The UI page path is now confirmed for this local manifest artifact. These results verify bounded data browsing only; they do not validate trace values or trace-to-RTL fidelity.

### Fresh-source WinUI inspection (2026-11-14)

Built the active release target `src/CircuitWeave.Studio.WinUI` with the pinned
.NET SDK 11.0.100 into a separate TEMP artifacts directory and inspected that
window once through the accessibility tree. The loaded `HybridCPU
PowerControlCsr` workspace displayed `Read-only`, `STRUCTURAL ONLY ·
UNQUALIFIED`, `PROOF NOT RUN`, `NOT RUN / NO PROOF`, and the warning that SHA
checks file bytes rather than Golden↔RTL equivalence. The visible view exposed
Architecture/HWIR/Source Map/SystemVerilog/Waveforms/Retire Traces/CPU
Inspector/Verification/IP Providers/Diagnostics navigation. No tool action or
project mutation occurred. The UI tree inspection does not verify the other
views' click-through or visual layout. The fresh Release `win-x64` build passed
with zero errors and the existing two `PhysicalReportProjection.cs` nullable
warnings plus `REACTOR_HOOKS_013` in `WorkbenchContent.cs`; this build warning
is tracked for review, not represented as a runtime defect.

### Fresh adoption continuation (2026-11-14)

The first-run inventory panel had an incorrect optional downloader-report path
hint (`downloaded/download-report.json`). Startup discovery reads the merged
`download-report.json` adjacent to `installation-report.json`; the primary
installation has that sibling report and the old hinted path does not. Updated
the empty-path message and placeholder. The separate `final` installation has
no adjacent downloader report, which remains a valid optional NotFound state.
No absolute user path or install/approval behavior was added. See [EXT00](EXT00_Baseline.md).

An independent source review found the private AppContainer input-tree copier
counted case-insensitive `HashSet` cardinality instead of every filesystem
entry. It now enforces 1,024 raw entries before metadata reads and rejects
case-only file/directory aliases. A real NTFS case-sensitive directory
positive control distinguished `CaseOnly.sv` from `caseonly.sv`; the alias and
1,025-entry negatives passed. Fresh EXT01 Release scripted checks then passed,
including the exact pinned Slang `--version` twice through AppContainer, with
the Release test seam absent and source action still blocked. The exact pinned
Yosys `-V` passed twice through bounded install-tree leases; source, script,
plugin, Tcl, Python and inline hooks remained refused. These checks do not
resolve the ambient AAP/ARP outside-read counterexample. See [EXT01](EXT01_Lsp.md)
and [EXT02](EXT02_Schematic.md).

After these edits, a fresh `dotnet build src\CircuitWeave.Studio.WinUI\CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64` passed with 0 errors and the same three unrelated warnings. The current Release ToolProviders smoke passed **119 assertions**; two symbolic-link cases were skipped because the runner cannot create links. The configured local profile validator again matched GTKWave executable/runtime pins and Yosys executable/eight DLL pins. Main and separate `final` installation-report readers both passed their live local-declaration checks; only the main installation currently has an adjacent optional downloader report.

The next combined WinUI Release `win-x64` build, after null-flow annotation in
`PhysicalReportProjection`, memoization of Workbench's initial expanded-group
set, and the owner-bound IP-binding JSON picker, completed with **0 warnings
and 0 errors**. EXT13 physical-reader smoke passed 45 assertions; EXT07 xUnit
passed 51/51. The picker keeps selection cancellation non-mutating, blocks
re-entrant opens, maps denied access to `Blocked`, and still requires a separate
read action. No interactive picker click-through was performed; the existing
EXT07 UX TODO retains that check. These changes do not promote physical or IP
metadata to verified evidence.

Fresh read-only GitHub Actions recheck still shows `studio-net11` run
`43071852927` and `ext-st00-baseline` run `43071852772` failed on remote SHA
`76b2b3b0b7d6d32cc93bb8dbfe0ea18b20958775`; all four latest-attempt jobs return
`steps: null` and `logs_url: null`, and downloading the Linux job log returns
404 `BlobNotFound`. These remote runs do not include the current local changes;
CI root cause remains unknown. No source action or EDA design was executed in
this continuation.

Fresh non-elevated isolation readiness read: `Containers`,
`Containers-DisposableClientVM`, `Microsoft-Hyper-V-All` and
`HypervisorPlatform` are disabled; `VirtualMachinePlatform` is enabled and the
hypervisor is present. `WindowsSandbox.exe` remains absent. QEMU is present but
its Authenticode status is still `UnknownError`; it was not launched. No
feature, elevation, download or VM changes were made. The disposable Windows
boundary remains unavailable.

### Current Windows Sandbox feasibility recheck (2026-11-14)

A fresh non-elevated `Win32_OptionalFeature` query returned
`Containers-DisposableClientVM=2`, `Microsoft-Hyper-V-All=2`,
`HypervisorPlatform=2`, `Containers=2`, and `VirtualMachinePlatform=1`;
`Win32_ComputerSystem.HypervisorPresent=False`, and
`%WINDIR%\System32\WindowsSandbox.exe` was absent. Direct
`Get-WindowsOptionalFeature -Online` returned elevation-required for those
features. No feature was enabled, no elevation or download was attempted, and
no VM or sandbox was launched. This confirms that a stronger guest-kernel
boundary cannot be tested on this host in the current session. Microsoft
documents the candidate boundary and its configuration in the [Windows
Sandbox overview](https://learn.microsoft.com/en-us/windows/security/application-security/application-isolation/windows-sandbox/),
[.wsb configuration reference](https://learn.microsoft.com/en-us/windows/security/application-security/application-isolation/windows-sandbox/windows-sandbox-configure-using-wsb-file),
and [installation requirements](https://learn.microsoft.com/en-us/windows/security/application-security/application-isolation/windows-sandbox/windows-sandbox-install).
Any future qualification must start with a copied, exact-hash tool/runtime and
immutable source snapshot, disabled networking, no writable host shares, and
independent staged-input positive plus ambient-ACL outside-read negative
controls. AppContainer/LPAC counterexamples remain valid; ST-EXT-01/02 source
execution remains **Blocked**.

### Continued adoption: UI reentrancy and Yosys script admission (2026-11-14)

Independent non-overlapping UI work closed two operation-state defects:
`ImportWizardWindow` now blocks re-entrant picker/scan/analyze/template actions,
preserves selections on picker cancel, and only enables Cancel for cancellable
work; `TemplatePreviewPanel` guards initial/open/read/save operations, disables
conflicting controls, reports progress, preserves the prior selection on picker
cancel, and cancels reads on unmount/path change. `WaveCruxCsvPanel` now disables
Cancel while its native picker is open, uses action-neutral cancellation
status, and explains that picker dismissal leaves the current selection intact.
The exact active WinUI Release `win-x64` build after these changes passed with
**0 warnings and 0 errors**. No GUI/picker click-through was run; implementation
notes retain interactive and accessibility debt, plus WaveCrux inline
validation debt.

EXT02 gained a test-only bounded `.ys` sentinel pair. Current profile-pinned
Yosys `0.70+368` and its eight pinned DLLs were recopied and hash-checked in an
owned Temp folder; the exact host executable ran a fixed synthetic HDL/script
and produced the bounded JSON marker under 20 seconds/64 KiB captured-output
limits. The same one-use-approved `-s hook.ys` action through the registered
runner was refused before process start and neither created a marker nor
overwrote a pre-existing sentinel. Independently reran the full focused Windows
`--blocked` harness: exit **0**, new creation/overwrite controls and existing
version/source/hook/DLL/PE/name/cancellation checks passed; one existing CA1416
warning remains. No project HDL was consumed and production gates were not
changed. This verifies script-hook admission refusal only; it does not qualify
the filesystem boundary.

The fresh read-only sandbox feasibility recheck found
`Containers-DisposableClientVM=2`, `Microsoft-Hyper-V-All=2`,
`HypervisorPlatform=2`, `Containers=2`, `VirtualMachinePlatform=1`,
`HypervisorPresent=False`, and no `WindowsSandbox.exe`; the direct optional
feature query requires elevation. No system feature, permission, VM, or tool
configuration was changed. Windows Sandbox remains an unqualified future
candidate; source execution stays **Blocked** pending an independent boundary
and full pinned-tool positive/negative matrix.

### Fresh toolchain, reader smokes, and Actions status (2026-11-14)

Current repo-pinned local SDK: `dotnet --version` = `11.0.100`; `dotnet --info`
reports MSBuild `18.12.2`, Windows x64, RID `win-x64`. Fresh `EXT02.Schematic`
Release and `EXT05.BusDecode` Release console suites both exited 0; the former
covered hostile/budget/cancellation/stale selection cases and the latter
five built-in decoders, digest/timebase/stale, duplicate/missing signals,
network/path, memory and cancellation negatives. These reader tests do not
execute WaveCrux or qualify WinUI event handlers.

Authenticated GitHub API recheck still lists `studio-net11` run `43071852927`
and `ext-st00-baseline` run `43071852772` on remote SHA
`76b2b3b0b7d6d32cc93bb8dbfe0ea18b20958775`, attempt 2, both failure. Each of
the four jobs has an empty runner name and zero steps; fetching the Linux
`studio-net11` job log returned 404 `BlobNotFound`. The actual local changes
are not part of those remote runs. Cause remains undetermined; these are not
test assertion failures and provide no CI PASS.

### Fresh startup/profile/install inventory validation (2026-11-14)

Re-ran ToolProviders.Smoke against the active per-user profile and both local
installation reports. `--validate-startup` passed: 13 declarations and 64
download metadata records loaded, no EDA launch. `--validate-profile` matched
the current GTKWave executable/runtime set and Yosys executable/eight DLLs to
their profile pins and confirmed expected Yosys version `0.70+368`, without
launching either binary. `--installation-report` passed for both
`CircuitWeave ExTool\installation-report.json` and the separate
`CircuitWeave ExTool\final\installation-report.json`; each full smoke run
reported 123 assertions, including current declared GTKWave and Slang executable
inspection. This confirms present bytes/declarations on this machine, not a
clean-image install, trusted installation provenance, or launch authorization.

### Further first-run and WaveCrux form UX corrections (2026-11-14)

`InstallationReportPanel` now hides an immutable startup downloader error when
the user changes that optional path or starts a manual reread; the new manual
read reports its own success or Blocked state. WaveCrux CSV inline validation
now covers digest syntax, exact supported protocol, tick range/timescale,
distinct exact VCD catalog anchors, and bounded local path syntax. Empty fields
remain required and keep Import disabled without showing premature errors.
Render-time path checks are string/path syntax only (maximum 32,767 characters)
and do not probe the filesystem; full local-drive/reparse/metadata policy stays
in the explicit Inspect/Import action. No import contract or trust policy was
weakened.

Independently reran after all current UI changes: WinUI Release `win-x64`
build passed **0 warnings, 0 errors**; EXT05 Release passed its five decoder
positive controls and stale/digest/anchor/budget/nonlocal/cancellation matrix;
ToolProviders full smoke passed **119 assertions** (two symlink controls
skipped because link creation is unavailable). Fresh startup/profile/both
installation-report validators also passed earlier in this continuation (13
declarations, 64 download metadata records, 123 assertions for each report).
No UI click-through or EDA process was part of these checks.

### BindingsExplorer and External Tools follow-up (2026-11-14)

A fresh read-only install review confirmed five configured executable SHA pins and
GTKWave/Yosys/CIRCT runtime identities; startup loaded 13 installation declarations
and 64 optional download metadata rows. `install.py --verify` passed for the primary
and separate `final` roots, but that bootstrap mode checks source archives/Git HEAD,
not extracted executable SHA. The Studio profile validators independently hash the
configured executable/runtime files. The downloader catalog contains failed HTTP
rows and remains metadata, not installed software or launch approval.

Actual `final/sources` data-only previews passed for FuseSoC
`pulp-axi/axi.core` + `pulp-common-cells/common_cells.core` and Bender
`bender/tests/cli_regression/Bender.yml` + `Bender.lock`. Smoke covers stale,
malformed, cancellation, size and inert hook content; no resolver or EDA process
ran. A test expectation was corrected because real Bender lockfiles use
`packages:` while manifests use `package:`. Edalize 0.6.8 is present in the dev
venv, but no `.eda.yml`/`.eda.yaml` input was found under `final/sources`, so no
Edalize capability was fabricated. The Release BindingsExplorer smoke and
ToolProviders 140-assertion smoke passed. UI handoff requirements for the existing
readers and shared registry are in `External_Tools_Refactor_Plan.md`; modernized
WinUI source was not changed.

### Verible formatter profile follow-up (2026-11-14)

Profile generation now records `verible-verilog-format.exe` as a separate
`verible-format` entry when the pinned lint package has the sibling binary.
The generator requires a native AMD64 PE executable under the ExTool root with
no reparse component and pins its own SHA-256; the package version is inherited
from the report's Verible lint declaration. Startup rejects a missing formatter
pin, different sibling path or mismatched package version when the sibling is
present. Formatter absence does not block lint. Its action still uses the fixed
formatter adapter and inherits the shared `verible` execution ceiling; profile
identity does not qualify DLL closure, publisher or source safety.

`pwsh -NoProfile -File eng/external-tools/Test-ExternalToolProfile.ps1` passed
all generator positives/negatives, including a wrong-architecture formatter
refusal that preserves existing profile bytes. ToolProviders Release smoke
passed 143 assertions (two symlink-creation cases skipped by the host), covering
startup-required sibling pin/version and profile basename alias refusal. The
actual primary installation generated to a temporary profile and its formatter
SHA matched `D8A01A12969DD75ADEFD7302430466C829BDE055878A6C3A0ADCB1941FDD8613`
for version `v0.0-4298-g085eef05`; profile runtime validator matched GTKWave,
Yosys and CIRCT maps without launching EDA. After read-only comparison confirmed
all pre-existing pins, limits and three runtime identities unchanged, the
per-user profile was regenerated. `--validate-startup` then passed with 13
install declarations and 64 downloader rows; `--validate-profile` passed on the
active profile. No formatter process was launched in this check. The modernized
WinUI handoff remains in the refactor TODO.

### Selected-file reader hardening follow-up (2026-11-14)

Independent code review found that the prior component-attributes check followed
by pathname open had a replacement window. Windows x64 now opens each component
relative to a held parent handle using `NtCreateFile`, `FILE_OPEN_REPARSE_POINT`
and `OBJ_DONT_REPARSE`, checks attributes on the opened handle, rejects files
with more than one hard link, and reads a bounded buffer with cancellation
checks. Directory opens disallow delete sharing; leaf opens allow read sharing
only, so an existing write handle blocks preview. A handle is registered for
cleanup before validation. BindingsExplorer Release smoke passed positive reads,
existing-writer refusal, ADS, parent-junction and hardlink negatives. File-symlink
creation was denied by this host and therefore skipped. No synchronized
rename/write/ABA stress was run; NT open/read may block between cancellation
checks, Windows same-user races are not established as a security boundary, and
non-Windows remains on pathname-based checks. This is only for data-only selected
file preview. No WinUI code or source-execution boundary changed.

Full core/WinUI solution revalidation after these changes:
`dotnet build CircuitWeave.Studio.slnx -c Release --no-restore` completed in
3m48s with 0 warnings and 0 errors. This compile check does not replace the
pending interactive modernized-UI acceptance tasks; no project source launch or
isolation proof was performed.

### Shared registry and bounded pipe lifecycle follow-up (2026-11-14)

`ExternalToolHostSession` now composes Graphviz and CIRCT host actions over one
in-memory registry and approval bridge, using only profile pins. Graphviz's
fixed `-V` response must match the configured version token; its render action
uses fixed `-Tsvg`, bounded DOT stdin/output, the existing strict SVG sanitizer,
and a session-owned work directory. CIRCT remains absent unless both executable
and runtime pins are complete. GraphLayout Release smoke passed with its fake
runner; ToolProviders Release smoke passed 149 assertions, including omitted
Graphviz pin, incomplete CIRCT pins, approval refusal, version mismatch and
cancellation. Neither smoke launched an installed EDA tool.

Security review found and fixed a common pipe lifecycle issue in
`BoundedProcessRunner`: stdout/stderr drains and stdin pumping now start
concurrently under the immediate post-start cleanup scope. A bounded child
fixture emits output before consuming a full input buffer, then independently
checks timeout/cancellation while stdin remains blocked and verifies the child
PID has exited. The lifecycle controls passed. `dotnet build
CircuitWeave.Studio.slnx -c Release --no-restore` passed after integration with
0 warnings and 0 errors; GraphLayout and the 149-assertion ToolProviders smoke
were rerun successfully. This validates the portable runner lifecycle and
adapter fixtures only; detached-child containment, installed Graphviz runtime
closure, host UI consent, and filesystem/network isolation remain unproven.
Slang/Yosys source execution stays **Blocked** pending the separate
isolation-evidence task; that task was not run here.

### SystemRDL reader missing-path follow-up (2026-11-14)

The raw SystemRDL observation API now declares a nullable path and rejects null,
empty and whitespace-only values before extension/path access. Its three
negative controls passed in a fresh full BindingsExplorer Release smoke, along
with stale, bounded preview, invalid UTF-8, cancellation, reader sharing,
junction and hardlink controls. The host disallowed symlink creation, so that
control was skipped. This smoke passed with zero real FuseSoC/Bender files and
launched no EDA tools; no reader executes SystemRDL, YAML, hooks or project
configuration. The modernized WinUI handoff remains open in the refactor TODO.
The subsequent `dotnet build CircuitWeave.Studio.slnx -c Release --no-restore`
also passed with 0 warnings and 0 errors, compiling the WinUI project without
changing its source.

### External host inventory diagnostic follow-up (2026-11-15)

`ExternalToolHostSession` now carries a host diagnostic when Graphviz is absent
from the trusted profile, alongside the existing CIRCT incomplete-runtime
diagnostic. Missing Graphviz remains omitted from the registry (it is not
created from downloader metadata), while the reason is available to a future
host-owned catalog. The new negative assertion passes in ToolProviders Release
smoke (150 assertions total); the full solution Release build also passed with
0 warnings and 0 errors. Fresh `--validate-startup` loaded 13 declarations and
64 downloader metadata rows; `--validate-profile` matched current GTKWave
runtime, Yosys executable+8 DLL and CIRCT direct-bin identities. Validation
hashed files only and launched no EDA tool. The WinUI catalog still does not
consume `ExternalToolHostSession`; its handoff and stale `IP Providers` text
remain explicit UI TODOs.

### FuseSoC reader input validation follow-up (2026-11-15)

`FuseSocCoreInspection.LoadAsync` now explicitly accepts nullable path input and
rejects null, empty and whitespace-only values before file access. Its three
regression cases passed in the BindingsExplorer Release smoke; selected-file
writer, junction and hardlink controls passed, while symlink creation was
unavailable. No real FuseSoC files or tool were used. `dotnet build
CircuitWeave.Studio.slnx -c Release --no-restore` passed with 0 warnings and 0
errors. This closes only malformed path handling in the raw CAPI text reader;
YAML resolution/hooks remain inert and the modernized WinUI reader handoff
remains open.

### Producer publication read-only consumer follow-up (2026-11-15)

EXT12 now has opt-in `--inspect-published-bundle` mode using the production
StudioWorkspaceLoader. The current consumer opened adjacent producer checkout
publications `golden-publication` (5 artifacts, 11 graph nodes) and
`dispatch-addiw-publication-v2` (11 artifacts, 884 nodes, about 68.7 MB
declared). Both were accepted as `StructuralOnly / verification NotRun`; the
larger set includes source inventory/dependencies, candidate RTL and VCD. This
is a file-only producer/consumer smoke against published bundles, not producer
authentication, RTL correctness, waveform semantics or formal equivalence. No
EDA process or hook ran. Separate producer CI and producer
revision/authenticity remain open.
The EXT12 mode also clones the bundle into a private temporary directory,
corrupts only the copied default HWIR, and requires a precise artifact-SHA
refusal. The 68.7 MB bundle's negative passed; original producer files stayed
unchanged and the harness scratch was cleaned. This is no same-user race,
source-authenticity, RTL or formal proof.

### Managed Graphviz installation discovery (2026-11-15)

Read-only inspection of both the primary and separate `final` installation
reports found no Graphviz declaration; a bounded filename inventory under
their managed `packages` trees found no `dot.exe`, and the active per-user
profile has no Graphviz pin. The adapter and shared-session tests remain valid
host code, but these managed installations currently expose no Graphviz
capability (`NotInstalled` / `NotConfigured`). A DOT artifact is data, not an
installed tool or launch permission. No download, install or process launch was
performed. The modernized UI must represent this absent state without deriving
providers from downloader metadata.

### Bounded Graphviz runtime inventory fixture (2026-11-15)

Added `GraphvizRuntimeSnapshot` as a bounded identity observation over `dot.exe`, direct DLLs in its bin directory, and a selected plugin/config tree. The isolated fixture passes positive inventory/current checks and rejects changed, added, and removed runtime files, missing `configN`, plugin directories outside the install root, executable aliases, and cancellation. This is fixture-only: there is no Graphviz installation in either managed install, no real plugin tree was inspected, and no Graphviz process was launched. The observation is not complete Windows loader closure, launch authorization, or a filesystem/network boundary; the process gate must bind `GVBINDIR` to trusted local profile data and recheck the map around execution. Do not infer Graphviz capability until an actual installation is explicitly pinned and inspected.

### Graphviz runtime/profile gate (2026-11-15)

The profile reader now parses an exact bounded `graphvizRuntime` identity map and requires its `bin/dot.exe` hash to match the tool pin. The shared `ExternalToolHostSession` omits Graphviz when the runtime map is absent and supplies `GVBINDIR` only from the trusted profile. Startup and the profile validator re-capture the inventory; the approved host checks it before and after its fixed version/render action. Execution limits are now registered for `graphviz`; the profile generator emits a Graphviz map only from a declared installation-report binary and local bounded runtime. Targeted snapshot and ToolProviders smoke pass, as do current local startup and pin validation. Both managed reports still lack Graphviz, so no real binary/plugin set or Graphviz generator-positive branch has been verified. These checks reduce stale-map risk but do not provide a complete Windows DLL-loader closure, publisher identity or process isolation; the separate isolation evidence task remains distinct.

Graphviz follow-up verification (2026-11-15): the profile-generator Windows fixture now covers the Graphviz-positive path with inert native PE files plus a local `config6` and plugin DLL; it checks deterministic identity/limits and refuses wrong-architecture executable and missing index while preserving the existing profile. These are generator mechanics, not actual Graphviz. Full ToolProviders smoke passes 154 assertions, including startup acceptance of current fixture pins and stale plugin/config refusal. GraphLayout smoke passes with a local runtime fixture and fake runner. Full solution Release build passes with 0 warnings/errors. Actual primary/final installations remain without Graphviz.

Snapshot fixture limit: an attempted Windows file-symlink/reparse negative case could not be created on this host and reported `SKIP Graphviz reparse alias fixture unavailable (IOException)`; no symlink refusal claim is made from this run. The snapshot implementation independently checks path components and rejects reparse attributes, but production tool behavior and race evidence remain for the separate proof task.

Independent Graphviz integration review (2026-11-15) found no direct profile/session gate bypass. Residuals confirmed by reviewer: map is not full loader closure, check-to-launch remains path-based/TOCTOU, reparse fixture skipped by host restrictions, no real Graphviz installation available, and minimal child environment (`GVBINDIR` only) still needs runtime validation against a real distribution. Keep capability unqualified until that package-level check and the separate execution boundary evidence are complete.

2026-11-15 EXT10 follow-up: `ApprovedCapabilityPanelSession.CreateFromHostSession` binds catalog readiness to the same host-owned Graphviz runtime map as the registry. Inspection re-hashes the runtime before reporting `Available`, blocks missing/stale maps, and the Run gesture rechecks after one-shot consent before invoking the bridge. The generic panel refuses Graphviz `render`; that action must remain on `GraphvizApprovedHost` so the existing SVG sanitizer stays in-path. EXT10 passes 31 assertions for current/missing/stale and stale-after-approval maps, no-process refusal and generic-render refusal. No EDA binary ran; actual package behavior remains unverified.

### EXT10 host readiness stale recheck (2026-11-15)

The non-UI capability catalog readiness contract now binds to `ExternalToolHostSession` via `ApprovedCapabilityPanelSession.CreateFromHostSession`. Graphviz `Available` requires the trusted profile runtime map to still match; missing or stale runtime maps are `Blocked`. The Run gesture rechecks Graphviz after one-shot approval and before bridge approval/process creation, consumes stale consent, and does not invoke the runner. The generic capability panel refuses Graphviz `render`, preserving `GraphvizApprovedHost` and its SVG sanitizer as the only render route. EXT10 Release smoke passes 31 assertions, including current/missing/stale/stale-after-approval and generic-render refusal; no EDA process ran. This is host readiness and stale checking, not a runtime boundary or proof of full DLL loader closure.

### EXT12 multi-RTL consumer view (2026-11-15)

The current read-only workspace API exposes up to eight bounded `StudioRtlPreview` records for captured SystemVerilog artifacts. It retains artifact ID, captured path/SHA, digest status and size, with strict UTF-8 preview text up to 1 MiB per file; large or invalid UTF-8 records remain listed with an unavailable reason. A diagnostic signals when more than eight artifacts exist. Legacy single-RTL properties remain a projection of the first artifact. The current producer `smt-rank-tail-candidate-v9` publication displayed both `smt-rank-tail-rtl` and `smt-rank-tail-testbench` in manifest order; a synthetic nine-artifact fixture confirmed the cap. No HDL was executed or semantically parsed.

Graphviz profile-generator hardening (2026-11-15): an installation-report version must now be one exact safe token before it can be persisted as a Graphviz version pin. The Windows fixture rejects a value containing spaces and confirms the prior profile file remains byte-for-byte unchanged; the suite passes. The example profile uses a replace-with-exact-version placeholder rather than implying a tested Graphviz release.

2026-11-15 CIRCT readiness: the shared host catalog preflights the pinned direct DLL map and rechecks it after approval; CIRCT version execution is routed through `CirctVersionProbe` for fixed argv, exact-version output and post-run stale detection. EXT10 passes 42 assertions; no real CIRCT process ran.

2026-11-15 CIRCT gate implementation: capability readiness checks the trusted EXE/direct-DLL map; post-approval Run goes through the dedicated exact-version probe, and successful probes recheck runtime after the process. Cancellation remains a Cancelled receipt; malformed typed maps fail closed. EXT10 44 assertions, ToolProviders smoke 154 assertions, full Release build 0/0. No real CIRCT process or source/hardware proof ran.

2026-11-15 Yosys version-only host route: the common registry now exposes only fixed `-V` when the profile has the exact Yosys executable pin, all eight fixed DLL pins and `ExpectedVersion`. The panel routes that capability through `YosysVersionProbe` with pre/post nine-file snapshot checks and exact version line matching. The default runner dispatches only this action to the existing fixed-action `WindowsYosysAppContainerRunner`, with a pinned copied install and empty input stage; the initial bounded-runner attempt failed because its cleared loader environment could not find DLLs under the separate `lib` tree. Actual per-user pinned binary/profile now returns `Yosys 0.70+368`, still **UNQUALIFIED**. ToolProviders smoke passes 172 assertions including panel approval, negative pin/output controls, in-run mutation and cancellation; full Release solution build 0 warnings/errors. No HDL/source action or isolation evidence was run; source execution remains **Blocked** and the path-based recheck still does not eliminate TOCTOU.

2026-11-15 GTKWave shared-session route: `ExternalToolHostSession` now registers GTKWave version/open actions only with the trusted EXE/runtime profile. A closed `gtkwave/open` token policy accepts only `--open-token` plus a 256-bit uppercase hex token; the host session maps it once, for two minutes and at most 32 concurrent previews, to an immutable digest-bound selection. Generic panel launch is blocked. `GtkWaveApprovedHandoff.OpenAsync(hostSession, preview, ...)` sends both version and viewer actions through the same bridge; actual EXT03 harness passed on the pinned 329-DLL install and P00 producer-origin trace with expected version, staged SHA, 41 pinned suite modules / 58 Windows modules observed, cancellation and cleanup controls. ToolProviders smoke now passes 184 assertions including mismatch, replay/expiry, capacity race, no-consent and version controls. The legacy no-session overload remains for compatibility and still creates a private host session; modernized WinUI migration to the shared overload and interactive UX remain open. This is a point-in-time viewer observation, not source/isolation/formal/waveform proof; those tasks remain separate.

2026-11-15 PowerControl CSR consumer follow-up: after receipt SHA validation, `StudioWorkspaceLoader` now parses the separately captured `power-control-run-hwir` bytes with the bounded `HwirGraphImport` and exposes a distinct candidate graph projection carrying that artifact SHA. EXT08 actual-producer smoke checks its separate identity, StructuralOnly trust, and top-module display-ID match with the default preview; stale run bytes remain rejected. Matching this identifier does not establish graph/HWIR equivalence, and the default graph, Formal NotRun state and overall trust remain unchanged. WinUI display remains a modernization TODO.

2026-11-15 VectorPod CSR receipt consumer: exact-project, bounded parsing now exposes the candidate, finite-simulation and verification receipt identities/counts as producer-reported data after binding their files and referenced MLIR/vector/12 simulation artifacts to the loaded manifest SHA and kind. The actual current producer v3 bundle passed EXT08 positive, scope/status/count/hash, duplicate/unknown field, depth/size, cancellation and missing-optional-receipt controls. Source/module hashes remain unauthenticated declarations; `hwirSha256` mapping remains ambiguous and is not presented as a file pin. The reported Icarus PASS is UNQUALIFIED simulation metadata, not formal proof; project trust remains StructuralOnly and Formal NotRun. No solver/Icarus/CIRCT/proof ran; WinUI display remains modernization TODO.

2026-11-15 CIRCT firtool separate identity: install report generator records a `circt-firtool` sibling observation only for the locked CIRCT archive; the profile generator independently hashes `firtool.exe` and its direct DLLs into `circtFirtoolRuntime`. Host startup/profile/session and capability-panel routes require that separate identity, fixed `--version`, explicit one-use consent, tight limits, and before/after runtime rechecks. EXT10 passed 74 fake-runner assertions; ToolProviders smoke passed 194 including strict profile JSON/alias/stale-identity controls; full Release solution build passed 0 warnings/errors; Studio cross-platform smoke passed. Installer unit suite passes 17 tests with only the cross-repository catalog-equality case skipped because the sibling checkout is absent. Real profile generation was verified to a temporary file by the setup fixture; actual firtool was not invoked. Runtime snapshot is inventory only, not loader closure or source isolation; modernized WinUI catalog/consent remains a TODO and source execution stays Blocked.

2026-11-15 firtool inventory activation: `install.py --refresh-inventory` now safely refreshes only the separate sibling declaration. It was run for both primary and `final` installation roots; `--verify` confirmed each local report resolves the distinct `firtool.exe`, and the report validator passed for each. The current AppData profile was regenerated only after a candidate diff showed all six existing pins, GTKWave/Yosys/CIRCT runtime identities, and prior local execution limits unchanged. `--validate-profile` confirmed the seven-tool profile and the host's exact fixed firtool action; `--validate-startup` now loads 14 declarations / 64 download metadata entries. The offline refresh fixture and both real report probes did not launch EDA tools. The actual firtool version, loader closure and modernized UI handoff remain unverified/open.

2026-11-15 firtool startup regression coverage: `ToolProviders.Smoke` now checks
the current declared firtool pin and direct-DLL map, missing runtime-map
first-run behavior, and changed-DLL stale detection through
`ExternalToolStartupSettingsLoader`. Release smoke passed 197 assertions. These
fixtures use the smoke apphost and inert DLL bytes; no EDA executable ran. This
does not establish firtool loader closure or source isolation.
2026-11-15 Icarus/vvp package integration: installer inventory refresh adds a
separate `iverilog` observation for the exact locked OSS CAD Suite package.
Profile generation keeps it inventory-only, and derives a distinct `vvp` pin
plus seven-file runtime identity. Studio registers only fixed bounded `vvp -V`
discovery through shared explicit one-use approval; extracted expected version
is candidate text from bytes, not observed CLI output. Generator fixtures and
candidate profile validation passed; installer tests passed 18 (one unrelated
downloader-checkout skip); primary and `final` inventory refresh/verify passed;
Release solution build passed with 0 warnings/errors; ToolProviders smoke passed
211 assertions. No EDA executable launched. No compile/sim/formal capability
claim is made; source execution remains Blocked pending independent isolation
evidence. Modernized WinUI work remains TODO.

2026-11-15 modernized Tool Center integration follow-up: after read-only review
confirmed backend capabilities were already present but the modernized catalog
mounted only Graphviz, the roadmap recorded why a narrow `src/WinUI3v2` edit was
essential; legacy `src/CircuitWeave.Studio.WinUI` remains untouched. The Tool
Center now mounts one shared host session for fixed version actions across
Graphviz, CIRCT/firtool, Yosys, Slang, Verible lint/formatter, and vvp. Per-row
inspect, approve, run, and revoke carry the selected capability identity;
selection changes revoke pending consent, and version inspection reads only the
selected capability. Icarus compile remains inventory-only; GTKWave uses its
separate preview handoff. The user-local profile was activated from a validated
candidate after confirming all existing pins, runtime maps, and limits were
preserved; iverilog/vvp entries were added and the prior profile was backed up.
Startup validation passed (15 declarations, 64 download metadata rows); UX11
projection smoke passed; ToolProviders smoke passed 212 assertions; Release
solution build passed with zero warnings/errors. The modernized WinUI
`--ux11-self-test` passed; its broad project emits existing nullable and WinRT
analyzer warnings. No EDA binary, version action, or interactive consent flow
ran. Native UI/keyboard/accessibility acceptance and actual version observation
remain open; source execution stays Blocked and isolation proof is tracked
separately.
### 2026-11-15 · GTKWave contextual timeline handoff

UX-141's timeline navigation now passes the unique inspected VCD artifact whose
filename matches the source recorded in the accepted workspace's VCD catalog,
as a `StudioWaveformArtifactSelection`. Ambiguous or absent matches open the
viewer without a selected trace. The selection includes project and
artifact identity, resolved path, observed SHA-256 and size. A remount key
ensures a fresh viewer candidate on each timeline handoff. The viewer only
prefills that candidate; it still requires Check candidate, a separate pinned
runtime recheck, and an explicit one-use Allow action before any GTKWave
process. Stale snapshot/artifact checks stay active.

Verification: modernized WinUI Release build succeeded with 0 errors and 124
warnings; `--ux11-self-test` passed. Independent security review confirmed the
timeline/viewer artifact identity remains exact and ambiguous filenames cannot
select a trace. No external tool was launched. Native click-through and
accessibility remain open.

### 2026-11-15 · Icarus passive inventory inspection

Tool Center coverage now fixes the safe state for `iverilog`: exact
report-selected x64 PE bytes may be passively observed as `ObservedUnpinned`,
while wrong path and non-PE bytes block; no host capability or executable
action is exposed. The actual primary and `final` report smoke each passed 223
assertions and confirmed matching `iverilog.exe` SHA-256
`D6FCB17A2FD25B045FF2F65437C162F57A7BF675C51E9A859C28BAA4338B3F87`. No EDA
binary was launched. Static inventory found `ivl.exe`, `ivlpp.exe`, target and
config assets in the suite; `iverilog -V` dependencies and child-process
behavior remain unverified, so no version route was registered.

### 2026-11-15 · Native Yosys fixed-version UI pass

The modernized Tool Center opened with the current accepted workspace and local
profile. Passive executable inspection matched the exact Yosys pin, then the
shared host inspection matched its executable plus eight runtime DLL pins and
reported `Available`; no process receipt existed before consent. One explicit
Approve enabled only the fixed version action. Run returned exit 0,
`CompletedUnqualified`, and `Yosys 0.70+368`; the one-use approval was consumed
and the UI returned to zero currently available observations. The receipt does
not provide elapsed time. This confirms the native positive consent/run path
only: denial, stale/missing pin, timeout/cancel, repeat/revoke, accessibility
and project-open/switch no-launch remain unverified. No HDL/source, project
input, proof or formal run occurred; Yosys source execution remains **Blocked**.

### 2026-11-15 · Actual pinned GTKWave viewer lifecycle

EXT03 ran on the `final` managed suite GTKWave binary and the producer
`dispatch-addiw-publication-v1` VCD whose manifest records the inspected digest.
The runtime snapshot included 329 pinned DLLs. The harness rejected stale VCD,
no-consent and wrong-version requests, verified cancellation left no process,
then opened the approved staged VCD and observed 41 pinned suite modules plus
58 Windows modules. It passed normal close/stage cleanup, held/reparse/depth
controls, timeout/cancel termination, process and output limits, and stale or
malformed runtime negatives; exit code 0. This establishes viewer lifecycle
behavior but leaves native Studio click timing/responsiveness open. The VCD
remains truncated, UNQUALIFIED, unmapped to RTL, and not formal evidence.

### 2026-11-15 · CSR receipt source cross-reference

The CSR candidate receipt reader binds each receipt source label to its expected
captured-source path suffix, then checks the digest against that exact entry.
Both absent-digest and resealed unique-unrelated-source substitution negatives
are refused. Actual PowerControl CSR v2 and CSR access v2 probes pass,
preserving StructuralOnly/Formal NotRun. This cross-check compares producer
declarations; it does not authenticate source content or simulation.
Modernized WinUI Release build succeeds with 0 errors (125 warnings), and its
Tool Center projection smoke passes; native picker behavior remains
unverified. No proof/evidence task was run.

### 2026-11-15 Icarus version-only integration supersession

The earlier entry saying Icarus was inventory-only is historical. The bounded
package profile, fixed `-V` registry action, AppContainer runner, active local
profile and synthetic consent/stale/cancel/timeout checks now pass. The actual
pinned package was only passively hashed/inspected, and no Icarus process ran.
Source compile and simulation remain **Blocked** pending independent
positive-control isolation evidence on pinned tools. No legacy WinUI files
were changed.

2026-11-15 setup template synchronization: `EXTERNAL_TOOL_SETUP.md` and the
committed profile example now cover typed CIRCT, Icarus and other runtime maps;
the example-shape regression checks every compiled limit key. Full ToolProviders
Release smoke passed 238 assertions, Windows profile generator fixtures passed,
and the example parsed as JSON. No external EDA executable ran.

## 2026-11-15 external-tools adoption continuation

- Separate pinned-tool multi-file isolation proof/evidence track: see
  `../roadmap/external-tools-isolation-evidence/README.md` and `PROMPT.md`.
  It covers snapshot intake, aliases/volumes/reparse paths, configuration and
  hooks, network, descendants, races, cancellation and cleanup on the actual
  pinned slang-server and Yosys. This task was not executed here; source
  execution remains **Blocked**.
- Integration recheck: ToolProviders Release smoke 238 assertions; EXT10 76;
  modernized WinUI3v2 Release solution build 0 errors / 140 warnings; UX11
  self-test PASS. Tool Center native navigation/search showed `Available: 0`,
  profile loaded but not runtime proof, and `NOT RUN`; no EDA binary launched.
- Security review caught and corrected the late-created Tool Center host-session
  unmount callback edge. The refreshed cleanup holder is tested by UX11; EXT10
  proves pending one-use consent is invalidated without runner invocation.
- UI/UX parallel work added descriptive automation names to the waveform viewer
  and moved UX-253 to Partial in `src/WinUI3v2/refactoring/UX14-accessibility.md`.
  Native UIA/Narrator/keyboard verification remains open.
- Follow-up validation: `--ux14-self-test` passed 40 navigation, shortcut,
  localization, and trust-label assertions; `tests/CircuitWeave.Studio.Smoke`
  passed its cross-platform smoke. These results do not substitute for native
  UIA/Narrator/keyboard acceptance or RTL/source isolation evidence.

Formal reader UX increment — 2026-11-15: the modernized SBY/EQY/MCY panel now
shows an explicit file-picker-cancelled state without clearing the previous
selection or captured report. UX11 semantic self-test covers a real temporary
`status` file snapshot and reference-preserving cancellation result; EXT06 reader
suite passed 64 cases plus capture. Full solution Release build: 0 errors / 141
warnings. Native picker cancel and producer-bound formal scope remain open; no
formal tool or proof was run.

Formal publication consumer increment — 2026-11-15: EXT14 now optionally
publishes producer formal-run candidates as indexed `CandidateRunProvenance`
and their linked raw reports as `VerificationReport`. Studio's EXT08 reader
loads the receipt only from the captured manifest and verifies the exact report,
RTL and waveform witness bytes, lengths, property IDs, tool ID and scope before
showing its inert summary. Studio synthetic reader positives and stale receipt,
wrong report bytes and unknown authority-field negatives pass; producer EXT14
Release build/suite pass. A synthetic candidate was published through EXT14's
real snapshot writer and the same temporary manifest loaded by Studio EXT08.
Producer-reported PASS remains UNQUALIFIED; StructuralOnly/Formal NotRun remain.
The Verification
dashboard now projects current formal summaries with scope/status and suppresses
them when stale; UX11 covers both states. No SBY, EQY, MCY, proof or source
execution ran. Python Runtime Inventory actions also gained explicit
UI Automation names/status summaries under UX-253; UX14 semantic self-test and
WinUI3v2 Release build passed, while native UIA/Narrator acceptance remains open.
Verible lint/formatter controls also received unique AutomationNames and UX11
checks; native focus/UIA/Narrator acceptance remains open.

### 2026-11-15 · First-run setup guidance with stale inventory and existing pins

The startup prompt previously recommended installing the core profile whenever
the installation report had no loaded binary declarations. That advice could
mislead users whose local profile already contained tool pins but whose report
was missing or unreadable. Guidance now recognizes the loaded pins and directs
the user to check report location/access in Tool inventory; it explicitly says
the report failure does not show that pinned tools are absent and must not
trigger reinstall. A ToolProviders regression covers the stale-report/pins
case. ToolProviders Release smoke passed 242 assertions; WinUI3v2 Release build
passed with 0 errors / 149 warnings, and UX11 projection self-test passed.
`git diff --check` passed. No external tool ran; source execution remains
**Blocked**, with isolation proof tracked separately.

### 2026-11-15 · Queue correction and SystemRDL accessibility increment

The stale queue statement that producer-bound formal receipts were a future
gate is now marked superseded. Current `FormalRunCandidateReader`, workspace
loader, `FormalRunCandidateSmoke` and the recorded producer→snapshot→Studio
exercise confirm manifest-bound report/RTL/witness intake as an unqualified
data-only candidate; `--formal-candidate-self-test` passed valid, stale receipt,
wrong-report and unknown-authority-field cases. No formal tool ran and producer
PASS remains unqualified. SystemRDL source-panel controls now have distinct
descriptive AutomationNames for path, file choice, raw read, recheck, cancel,
status and bounded output; UX11 checks presence and uniqueness. Combined
WinUI3v2 Release build passed with 0 errors / 147 warnings and UX11 passed.
Native UI Automation/keyboard/Narrator acceptance remains open. No EDA,
proof/evidence or source execution ran.

### 2026-11-15 · Registry audit and PeakRDL panel accessibility increment

Current-state review found ten host-declared fixed-version routes in WinUI3v2;
the managed installation has no Graphviz binary/profile pin, while SBY/EQY/MCY
remain report readers and ROHD/wellen source-only. No missing launch capability
was added without a trusted installed pin and action contract. Corrected two
stale roadmap/implementation statements: producer-bound formal candidate intake
is now marked implemented with report/RTL/witness digest binding, and the
refactor-plan intro no longer claims that Tool Center only registers Graphviz.
EXT06's earlier unindexed-projection audit is explicitly marked historical and
superseded by the current producer-bound handoff. PeakRDL dump controls
now expose descriptive AutomationNames across selection, read, cancellation,
status, address lookup, filtering and summaries; UX11 checks presence/uniqueness.
The combined WinUI3v2 Release build passed with 0 errors / 147 warnings and
UX11 passed. Native UIA/keyboard/Narrator acceptance for this panel remains open.
No EDA or proof/evidence process ran.

### 2026-11-15 · Formal Report trust disclosure correction

The Formal Report panel previously used its generic no-independent-scope notice
even when it was opened from an exact current EXT14 manifest-bound candidate.
It now distinguishes caller-selected unbound files, a current producer-declared
candidate and a stale candidate. The current case states that scope/report bytes
are manifest-bound but do not authenticate execution or qualify PASS; Formal
remains NotRun. UX11 covers all three states. The combined WinUI3v2 Release
build passed with 0 errors / 147 warnings and UX11 passed. Native linked-report
picker and workspace-switch acceptance remain open. No report scan, EDA process
or proof/evidence run was performed.

### 2026-11-15 · Python Runtime cancellation feedback and native report fallback

Python Runtime explicit Cancel now reports the request, then an operation-specific
no-result outcome for inventory, recheck, package metadata and declaration review.
The recheck message makes clear that the existing snapshot was not refreshed;
selection-change cancellation remains NotRun and cannot be overwritten by the
explicit-cancel completion. UX11 checks all four projections, one-shot
operation binding and suppression after selection invalidation. The combined
WinUI3v2 build and UX11 self-test pass. Native Verification navigation on the
actual accepted `hybridcpu-smt-rank-collected` workspace showed zero manifest-
bound formal reports, so there was no producer candidate for a native positive
handoff check. This is the expected explicit fallback; no files were selected
or scanned. Native keyboard/Narrator timing remains open. No Python or other
EDA process, proof or evidence run occurred.

Native UI follow-up: the rebuilt app opened the accepted workspace's Tool Center
with the local profile Loaded, `Available: 0` and host runtime NOT INSPECTED.
Tool Center navigation did not trigger inspection or launch. The accessibility
tree exposed catalog/search controls, and screenshot-backed keyboard traversal
moved focus from search to Clear. However, the computer-use `focused_element`
summary continued to report the Explorer filter field, so it is not reliable
focus evidence for this window. Record direct UIA/Narrator traversal and native
picker behavior as open; no tool process ran.

## 2026-11-15 · Verible and WaveCrux cancellation UX

Verible Cancel now separates the request message from completion. Lint and
format rechecks retain the captured output while explicitly warning that the
current source was not reverified; explicit completion is tied to the exact
operation and suppressed after source invalidation. WaveCrux CSV cancellation
now completes with an operation-specific status and clears its marker on
selection invalidation or unmount. UX11 covers status semantics and WaveCrux
cancellation binding. Native keyboard/Narrator timing remains unverified; no
EDA or proof/evidence ran.

## 2026-11-15 · RTL mapping compatibility and cancellation UX

The actual producer `StudioSnapshotPublisher` now has a Studio-only data reader
and text-only Verification projection for its fixed `rtl-mapping-candidate.json`
v1 sidecar. The sidecar is unindexed and has no manifest SHA; source-symbol
and target identity claims remain unanchored. Reader failure is non-fatal to
StructuralOnly workspace load; UI displays at most 100 rows as UNQUALIFIED
text with no navigation/highlighting. Its dedicated producer→loader smoke
passed the actual publisher positive and 19 wrong-binding/schema/duplicate/
order/size/encoding/status/missing-sidecar controls. Independent security review
found no concrete trust-boundary defect.

GTKWave Cancel now reports exact-operation outcomes for runtime, preview, VCD
read/index and viewer handoff, including retained result and uncertainty copy.
Catalog parity smoke checks all ten version-only card routes. UX11 passed
Verible, WaveCrux and GTKWave operation-bound cancellation tests. WinUI3v2
Release build passed with 0 errors / 147 existing warnings; full Studio
solution Release build passed with 0 errors / 147 warnings; `git diff --check`
and targeted whitespace scans passed. Attempted native open of the fresh
apphost did not expose a targetable window, so no native UI acceptance is
claimed. Native UIA/Narrator and project-switch acceptance remain open. No EDA,
RTL execution, formal proof or separate isolation proof/evidence was run.

CI status for this local iteration: not verified. GitHub CLI is unavailable;
the unauthenticated Actions API endpoint for the configured remote returned
404, and these worktree changes have not been pushed as a CI revision. This is
not a CI pass or failure diagnosis; local Release builds and focused smoke
results are recorded above.

## 2026-11-15 · Fresh-build Tool Center and mapping fallback native smoke

Follow-up supersedes the earlier apphost-selection limitation above: the fresh
WinUI3v2 Release apphost exposed a targetable window after process/window
refresh. On the actual accepted `hybridcpu-assist-ranked-candidate-chain`
workspace, native Tool Center showed the local profile Loaded, Available 0 and
host runtime NOT INSPECTED. Searching Yosys exposed its fixed-version card and
Blocked source-execution disclosure; no inspect/approve/run action occurred and
the filter was cleared. The native Verification dashboard expanded the
RTL mapping sidecar fallback and showed zero rows, no supported v1 sidecar,
unindexed/UNQUALIFIED wording and no navigation/highlighting. No external tool
was inspected or launched. This does not verify positive candidate row layout;
UIA/Narrator, keyboard and workspace-switch acceptance remain open.
