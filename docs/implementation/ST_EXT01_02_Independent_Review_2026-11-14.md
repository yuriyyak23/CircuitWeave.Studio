# ST-EXT-01/02: независимый локальный review, 14 ноября 2026

Проверка отдельным агентом, без изменения production-кода и без снятия gates.
**Slang source sessions и Yosys source execution остаются Blocked.**
Это текущие локальные результаты, не CI, не квалификация sandbox и не доказательство C# ↔ HWIR ↔ RTL.

## Проверенные команды и результат

Из корня Studio, PowerShell, установленный SDK из `global.json`:

```powershell
dotnet run --project tests/CircuitWeave.Studio.EXT01.Lsp -c Release --no-restore
$profile = Get-Content -Raw (Join-Path $env:LOCALAPPDATA 'CircuitWeaveStudio/external-tools.local.json') | ConvertFrom-Json
$slang = $profile.tools | Where-Object id -eq 'slang-server'
dotnet run --project tests/CircuitWeave.Studio.EXT01.Lsp -c Release --no-restore -- --slang-blocked $slang.executable $slang.sha256
$yosys = $profile.tools | Where-Object id -eq 'oss-cad-suite'
dotnet run --project tests/CircuitWeave.Studio.EXT02.YosysInstallation -c Release --no-restore -- $yosys.executable $profile.yosysRuntime.libraryDirectory --blocked
```

Все три процесса завершились с кодом 0. Сборка вывела существующие CA1416 предупреждения.
Slang pin профиля: `B257EFD3177ADF7360B942179FB8083E5ED1A37186304F23595F20CA2E73B9F3`.
Slang версия профиля `v0.3.1`; native version probe в этом review не запускался.
Yosys executable SHA-256: `D97C400B77E048B1EC4578FAFFED4C6D40C33BEFB2AAE30AD82AF85F635ADF41`;
совокупная identity executable + восемь DLL:
`5FE1B81D9D17E88223D2B23CFC9791471717B23B6C1D0D063428999B49DCBEA8`.
Реальный разрешённый `yosys -V` прошёл stage/install leases и проверку `Yosys 0.70+368`.
Отчёт установки или совпадение SHA сами по себе не разрешают запуск.

| Покрытие | Локальный результат |
|---|---|
| Scripted LSP: multifile/macros/generate, definitions/references/diagnostics | PASS; реальный EDA не запускался |
| Scripted LSP: stale bytes/version/context, host mutation, remote URI, malformed UTF-8/framing, oversized message, timeout/poisoning, workspace command | PASS |
| Source hardlinks materialized as separate staged bytes; project config excluded | PASS scripted contract |
| Реальный pinned Slang: persistent/direct approved source request | PASS отказ до исполнения, не source analysis |
| Реальный Yosys: single/multifile/direct approved source request | PASS Blocked, без HDL execution |
| Yosys `-s`, `-m`, `-c`, `-y`, inline plugin injection | PASS отказ до запуска |
| Yosys changed/missing DLL, wrong PE/name, cancellation | PASS |

## Дополнительные безопасные Temp-пробы

Отдельные PowerShell/.NET проверки использовали только новые собственные временные каталоги и удалили их после закрытия handles. Это проверки ОС, не production broker и не EDA.

1. Открыт `parent/stage/source.sv` через `File.Open(Open, Read, FileShare.Read)`, затем вызван `Directory.Move(parent, parent + '-moved')`: ОС отказала в доступе. Результат не доказывает безопасность всех алиасов, томов или reparse races.
2. Создан writable `MemoryMappedFile` через исходный `FileStream(ReadWrite, ReadWrite|Delete)`, создан writable view и закрыт исходный stream. Последующее открытие файла через `File.Open(Open, Read, FileShare.Read)` отказало с sharing violation. Для этой конструкции lease не мог бы успешно получить file pin. Проверка не охватывает все native section/mapping варианты. Первая попытка с null map-name была отклонена PowerShell binding; повтор использовал уникальное непустое имя и дал описанный результат.

## Review кода и открытый риск ACL

`SlangExecutionPolicy.IsSourceExecutionEnabled` и `YosysExecutionPolicy.IsSourceExecutionEnabled` возвращают `false`; production source ветки отказывают до child launch. Общий runner создаёт suspended child, назначает Job Object до resume, ограничивает active process count единицей и process/job memory 2 GiB, включает kill-on-close, задаёт child-process policy и список наследуемых handles. Это обзор механизма; реальную работу этих ограничений этот review повторно не квалифицировал.

`WindowsAppContainerReadOnlyTreeLease` сверяет точный набор entries и SHA, держит read-share file/directory handles, повторно проверяет hashes и набор после lock. Однако `RestrictTree`, `ApplyFileAcls` и `ApplyDirectoryAcls` применяют ACL **по пути до приобретения всех pins**. Проверка `CheckComponentsNoLinks` и последующий `SetAccessControl` не являются атомарной операцией. Hardlink не является reparse point; применение ACL к такой подстановке потенциально затрагивает тот же file object по внешнему алиасу. Поздний отказ SHA не откатывает ранее изменённый ACL. **Exploit этим review не воспроизведён**: это существенный незакрытый механизм риска, а не доказанный обход production gate.

Рекомендуемая следующая отрицательная проверка: только на собственных Temp-файлах поставить barrier между path check и ACL mutation; подставить hardlink/reparse alias к внешнему sentinel, затем независимо проверить bytes, identity и ACL sentinel. Нужны положительный контроль возможности подстановки и неизменность внешнего ACL при отказе. Дизайн исправления должен привязывать identity/volume/link policy и изменение ACL к одному проверенному handle; простой повтор path check или SHA после ACL недостаточен. Source intake в `LocalSourceProbe` также остаётся path-based check/open, а cleanup — path-based best effort; отдельно нужны hostile replacement и crash/recovery проверки.

## Что не выполнено и следующий gate

Не выполнены actual pinned Slang/Yosys source sessions через новый lease с независимыми host-positive/sandbox-negative контролями outside include/index, aliases/volumes, config/hooks с writable marker, network, descendants, mid-run cancellation and timeout. Существующий `SlangOutsideReadProbe` сейчас попадает в production Blocked; его отсутствие положительного наблюдения нельзя засчитывать за filesystem denial. WSL/MXC не исследовались и production boundary не заменяют. Позднее production recovery одноразовых runner-ов проверено отдельно в [EXT01 implementation log](EXT01_Lsp.md); оно не является проверкой source-session crash behavior.

ACL-alias barrier/race fixture был выполнен в последующем follow-up ниже. Текущий следующий приоритет — отдельное решение полной filesystem boundary, затем фактические pinned-tool source-session отрицательные сценарии с положительными контролями. До выполнения независимого набора source gates сохраняются Blocked.

## Follow-up after review: handle-bound ACL and current gate

The recommendation above was acted on in a later Studio iteration. `WindowsAppContainerReadOnlyTreeLease` now pins directories root-first and files with `READ_CONTROL|WRITE_DAC`, opens final path components with `FILE_FLAG_OPEN_REPARSE_POINT` and checks handle attributes, then applies each non-null protected DACL through handle-based `SetSecurityInfo`; the lease no longer re-resolves file/directory paths for ACL mutation. A new barrier immediately before ACL application attempted to replace the pinned source leaf with a hardlink to an outside sentinel. The NTFS replacement was denied, the valid lease completed, and the independently inspected sentinel bytes and DACL were unchanged. The before-pin hardlink control still proves that same-volume alias creation itself is possible. A junction race positive control then resolved an external target successfully; swapping the validated stage root to that junction was rejected at the pinned root handle, and external file/directory DACLs and bytes remained unchanged. The junction was removed explicitly and the original stage restored.

Fresh shared-consumer tests then passed for actual pinned Slang `--version` and fail-closed source request, actual pinned Yosys `-V` and source/script/plugin/Tcl/Python/DLL/PE/name/cancellation controls, and actual pinned Verible lint/format live suites. The synthetic production-shared differential was also rebuilt and rerun: host and AppContainer can still read `%WINDIR%\win.ini` under its ambient `ALL_APPLICATION_PACKAGES` grant. Thus the reviewed path-target ACL side-effect race is mitigated for the tested barrier, while the independent filesystem-boundary risk remains confirmed. ST-EXT-01/02 source gates remain **Blocked**; real pinned-tool outside-include/index/config/hooks/alias/network/descendant/cancel/timeout source-session coverage is still required. One-shot runner artifact crash recovery was separately implemented and tested later; it does not cover source-session recovery.

## Follow-up after independent pinned-consumer include probes (2026-11-14)

The exact pinned-tool positive/negative pair was executed for both consumers. Each test gives an external, separate Temp header a verified directory and file DACL explicitly allowing `ALL APPLICATION PACKAGES` ReadAndExecute; a marker distinguishes an actual read from an error on the selected HDL. Pinned Slang host and AppContainer both returned the marker-dependent staged definition. Pinned Yosys host and AppContainer both returned exit 0 and the marker-dependent `$not` cell. Both opt-in probes now return process exit code 2 when this boundary failure is reproduced, and exact probe cleanup left no tool process or matching Temp fixture. Ordinary user-only direct and alias paths remain denied; that does not cover broad ambient grants.

This closes one evidentiary gap (the pinned consumer was previously not proven to read the controlled outside file) by proving a counterexample for both tools. It does not close the required isolation gate. Production source actions remain disabled and fail closed. A stronger OS boundary is now required before extending the remaining independent include/index/config/hooks/race/network/descendant/lifecycle matrix. WSL, LPAC, BFS and MXC research do not qualify that production boundary. Details and reproduction commands are in [EXT01](EXT01_Lsp.md) and [EXT02](EXT02_Schematic.md).
