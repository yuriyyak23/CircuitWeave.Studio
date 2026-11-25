# Proof/evidence: изоляция выполнения external tools

> Целевая квалификация disposable guest остаётся отдельной задачей. В текущем UIv2 существуют ограниченные явные WSL эксперименты Yosys и boardless nextpnr. Native Slang/Yosys source policy закрыта. Исторические прогоны ниже действуют только для своих pins, inputs и host. [Матрица providers](../../architecture/PROVIDERS.md#stage-8-wsl-experiments) · [Acceptance](../../current/BLOCKERS.md).

Статус: **Blocked / исследование**, 14 ноября 2026. Этот план отделяет
доказательство безопасной границы выполнения от повседневной интеграции
инструментов. Рабочее задание: [PROMPT.md](PROMPT.md). Общий статус продукта:
[External Tools Adoption](../External_Tools_Adoption_2026-11-10.md).

## Основание и пределы

На фактических закреплённых slang-server и Yosys уже воспроизведено чтение
внешнего файла, разрешённого широким Windows ACL, из AppContainer. Поэтому
source execution обоих инструментов **Blocked**. Успешный version probe, smoke,
hash, WSL, MXC, AppContainer/LPAC или работа отдельного контроля не являются
доказательством production boundary. Подробнее: [checkpoint](../../implementation/ST_EXT_Current_Checkpoint_2026-11-14.md)
и [независимый обзор](../../implementation/ST_EXT01_02_Independent_Review_2026-11-14.md).

## Очередь доказательств

- [ ] Зафиксировать threat model, assets, trust boundaries, same-user угрозы,
  идентичность host/guest и критерии отказа; выбрать проверяемую disposable
  boundary. До её готовности не включать source execution.
- [ ] Snapshot intake: скопировать и хешировать разрешённый многофайловый набор;
  проверить stale, неполный набор, изменение при копировании, подмену и отказ;
  результаты привязать к точным байтам и pinned runtime.
- [ ] Том и aliases: independent positive/negative controls для внешних файлов,
  hardlink, symlink/junction/reparse, short names, UNC/device/ADS и доступных
  томов; подтвердить фактический путь и содержимое контрольного объекта.
- [ ] Config/index/hooks: домашние и рабочие каталоги, environment, search paths,
  пользовательские config/index, scripts/plugins/Tcl/Python и специфичные для
  каждого pinned инструмента механизмы; показать, что positive control работает.
- [ ] Сеть: доказать отказ исходящих и входящих каналов и DNS при работающем
  положительном контроле, включая наследуемые handles и дочерние процессы.
- [ ] Процессы и ресурсы: проверять потомков, наследование, пределы времени,
  памяти, stdout/stderr и файлов, отмену и принудительное завершение дерева.
- [ ] Гонки и cleanup: параллельные замены и алиасы, отмена в каждой фазе,
  сбой host/broker/guest, recovery после перезапуска, незатронутые внешние
  sentinel и ограниченная очистка только принадлежащих запуску ресурсов.
- [ ] Независимо повторить матрицу на точных pinned slang-server и Yosys с
  положительными контролями; записать версии, hashes всех требуемых компонентов,
  конфигурацию boundary, команды, результаты, пропуски и артефакты.
- [ ] Провести независимый security review реализации и evidence. Отдельно
  документировать остаточные риски, доверенные компоненты и требования packaging.
  Только после закрытия всех применимых пунктов рассматривать изменение gate.

### Формат приемки для каждой строки матрицы

Для воспроизводимого результата записывать один case record со следующими
полями: ID сценария и применимый инструмент; точные executable/runtime
версии и SHA-256; identity boundary и hashes её конфигурации/broker; identity
fixture и ожидаемые входы; позитивный контроль и наблюдаемый результат; негативный
контроль, ожидаемый отказ и фактический канал наблюдения (не только exit code);
фазу отмены/гонки/сбоя; процессы и ресурсы до/после; cleanup принадлежащих запуску
ресурсов и сохранность внешнего sentinel; команду, артефакты и ограничения.
Если пункт неприменим к инструменту, объяснить почему. Если контроль не стартовал,
положительный контроль не сработал или результат нельзя наблюдать — помечать
`INCONCLUSIVE / NOT RUN`, а не `PASS`. Закрытие требует отдельно отмеченного
независимого повторения для slang-server и Yosys на тех же pinned bytes.

Каждый пункт требует воспроизводимого отрицательного сценария, работающего
положительного контроля, наблюдаемого результата и независимой проверки;
отсутствие тестового объекта или диагностики не считать успешным отказом.
Вывод о boundary не означает C# ↔ HWIR ↔ RTL или formal equivalence.

## Текущий запуск: readiness и admission, 2026-11-14

[Threat model и матрица](THREAT_MODEL.md) зафиксированы как проект, без утверждения о готовой реализации. Свежий read-only `Get-CimInstance Win32_OptionalFeature` показал `Containers-DisposableClientVM=2`, `Microsoft-Hyper-V-All=2`, `HypervisorPlatform=2`, `VirtualMachinePlatform=1`; `Win32_ComputerSystem.HypervisorPresent=False`, `Test-Path <WINDIR>\System32\WindowsSandbox.exe` = `False`. Компоненты не включались. Подходящая disposable boundary в этом запуске не подготовлена; все строки новой матрицы остаются непроверенными. Следующий конкретный шаг — предоставить заранее подготовленный и идентифицированный disposable guest с отдельным ядром, отключённой сетью и без writable host shares, затем реализовать ограниченный broker и начать матрицу с multifile positive/outside-read negative на обоих pins. До этого source execution **Blocked**.

Свежие Release сборки и admission checks, их команды и ограничения записаны в [implementation note](../../implementation/ST_EXT_Boundary_Evidence_2026-11-14.md). Они не закрывают пункты boundary.

Дополнительная локальная MXC исследовательская проверка (2026-11-14) прошла: фактический pinned Slang, selected include/navigation positive controls, stale/approval/version refusal, cancellation остановила наблюдаемый root process, а cumulative stdout quota отказала выше лимита и poisoned stream повторно. Это не disposable boundary: harness сам предупреждает, что C:-only deny обходится на других томах. Child, inheritance и реальные stdout/stderr flood сценарии пропущены: необходимые helper/flood executables отсутствуют в текущем snapshot. Подробности: [implementation evidence](../../implementation/ST_EXT_Boundary_Evidence_2026-11-14.md).

Проведена дополнительная попытка реальных child/flood MXC probes: три исследовательские fixture собраны и сверены по SHA-256, однако probe дважды завершился `BackendError: writing to the sandbox stream failed` до появления child/flood assertion. Живых процессов и оставшихся probe install dirs не найдено. Эти случаи остаются inconclusive. Отдельный `JobPolicyLauncher.cpp` не собрался из-за C2664 в CreateProcessW command line. См. [подробный лог](../../implementation/ST_EXT_Boundary_Evidence_2026-11-14.md).

MXC harness wiring was corrected (PID marker parsing after banner, flood payload basename, explicit launcher mode). Baseline pinned-Slang research suite passed again, but the child/flood suite still stopped with `BackendError: writing to the sandbox stream failed` before relevant assertions. No matching live processes or probe temporary directories were found afterward; compiled fixtures remain under harness `bin` and cleanup is outstanding. This does not qualify process/flood controls. See [implementation evidence](../../implementation/ST_EXT_Boundary_Evidence_2026-11-14.md).

Свежий MXC volume alias probe подтвердил C-only escape на D:, extended path, volume GUID, Win32 device path и directory junction, плюс отказ при deny обеих букв; file symlink пропущен без рабочего host positive control. Независимый MXC loopback/process probe прошёл: host positive control child exit 42 и loopback success; MXC child тоже exit 42, loopback вернул Winsock 10013. Это наблюдения исследовательских политик, не production boundary. Команды и fixture hashes записаны в [implementation evidence](../../implementation/ST_EXT_Boundary_Evidence_2026-11-14.md).

Расширенный process/network MXC harness с JobGuard завершился успешно: host/MXC child, лимит активных процессов и breakaway controls, IPv4 loopback, независимое наблюдение остановки payload при owner termination, job kill-on-close, `MxcContainer.Kill()` и отмена callback. Подробные наблюдения и точные hashes: [implementation evidence](../../implementation/ST_EXT_Boundary_Evidence_2026-11-14.md). Это конкретная исследовательская policy и fixture; production boundary не квалифицирована.

Fresh host positive/negative handle inheritance fixture and shared AppContainer runner control passed: inheritable vs non-inheritable job handles, broad inherited event, explicit handle allowlist, and refusal of two unrelated events by AppContainer child (`STATUS_INVALID_HANDLE`). Same fixture checked scrubbed environment and stage-bound profile/temp paths. Exact command/hash and scope are in [implementation evidence](../../implementation/ST_EXT_Boundary_Evidence_2026-11-14.md). Applies to shared one-shot runner and this fixture; persistent Slang and general boundary remain unqualified.

Свежий повтор host + shared AppContainer handle-inheritance harness прошёл с теми же assertions; fixture hash и границы результата записаны в implementation evidence. Cleanup созданных ранее MXC child/flood EXE не выполнен: адресные команды удаления отклоняет execution policy, файлы остались под EXT01.MxcProbe `bin\ResearchFixtures` и в отдельной Temp-папке. Это явно остаётся cleanup gap, не влияет на результат handle probe.

Свежие opt-in pinned consumer probes повторили внестадийное чтение с работающими staged и host-positive controls: slang-server прочитал AAP-readable внешний header из AppContainer; Yosys прочитал тот же тип exact outside include и выдал `$not` marker. Оба exit 1 ожидаемо на boundary failure. Slang direct/hardlink/8.3/junction denial повторились; device namespace inconclusive, так как сам host Slang не разрешил путь. Owned Temp fixtures и tool processes очищены. Полные команды, версии/hash identity и warnings внесены в [implementation evidence](../../implementation/ST_EXT_Boundary_Evidence_2026-11-14.md). Production gate остаётся Blocked.

Текущий Yosys `slang.so` plugin probe не прошёл staged file-path positive control: pinned Yosys `read_slang` дал `Unknown error`; stdin module/package positives прошли, standalone Slang path reads также завершились ошибкой. Это неполная compatibility probe, не security denial. Затем Yosys `--blocked` suite повторно прошёл с hook/refusal controls. Exact plugin hash, version, артефакты и ограничения записаны в [implementation evidence](../../implementation/ST_EXT_Boundary_Evidence_2026-11-14.md).

Свежий EXT01 Release scripted snapshot/race suite и `--stage-mutation-appcontainer` прошли; details ограничены текущим AppContainer и не устраняют outside-read counterexample. Formatter harness version pin исправлен на фактический `v0.0-4298-g085eef05` и hash совпал, но новый запуск остановился на `ProcessFailed` до timeout/cancel/quota; harness не выводит bounded stdout/stderr, причина не установлена. Temp cleanup formatter probe подтверждён. Следующий шаг — улучшить только probe diagnostics и повторить. См. [implementation evidence](../../implementation/ST_EXT_Boundary_Evidence_2026-11-14.md).

Formatter AppContainer positive control теперь действительно использует pinned Verible и synthetic SV, проходит formatting и отклоняет inplace action. Но timeout/cancel/quota lifecycle часть по-прежнему посылает `WAIT`/`SPAM` formatter executable; эти sentinel modes существуют только в отдельном `AppContainerProbe.cpp`, так что кейс заканчивается ProcessFailed до проверки лимитов. Memory/crash suite пока отложена: она создаёт persistent recovery journal, а известные мои fixture binaries не удаётся удалить из-за policy rejection. Подробности и конкретные следующие исправления зафиксированы в [implementation evidence](../../implementation/ST_EXT_Boundary_Evidence_2026-11-14.md).

Pinned Verible focused harness теперь отделён от `WAIT`/`SPAM` lifecycle fixture: synthetic staged formatting positive и inplace refusal прошли на актуальных version/hash pins. Отдельная Job Object memory/crash recovery suite прошла с host 128 MiB positive, AppContainer 64 MiB denial, fail-closed invalid limits, cancellation, exact journal cleanup, owner crash и partial-stage recovery с сохранёнными caller/unrelated sentinels. Подробные evidence и точные hashes/команды записаны в [implementation note](../../implementation/ST_EXT_Boundary_Evidence_2026-11-14.md). Старые artifacts предыдущих попыток остаются; удаление запрещено policy и не засчитывается как cleanup.

Обновление 2026-11-15: fixed native shared-AppContainer fixture теперь отдельно подтвердил live WAIT timeout, caller cancellation и 32 KiB stdout flood с 4 KiB capture quota; host positive controls подтвердили ожидание и точные 32 KiB. Полная Job Object memory/crash recovery suite повторно прошла; fixture hash и команды в [implementation evidence](../../implementation/ST_EXT_Boundary_Evidence_2026-11-14.md). Один пустой stage от неудачного первого запуска и старые MXC/race artifacts не очищены: execution policy отклоняет адресное удаление, поэтому cleanup gap остаётся.

Обновление 2026-11-15 (readiness): хотя `Get-WindowsOptionalFeature -Online` потребовал повышение, текущий read-only `Get-CimInstance Win32_OptionalFeature` вернул `Containers-DisposableClientVM=2`, `Microsoft-Hyper-V-All=2`, `HypervisorPlatform=2`, `VirtualMachinePlatform=1`; `HypervisorPresent=True`, `WindowsSandbox.exe` отсутствует. Поэтому Windows Sandbox/Hyper-V boundary не доступна на текущем host. Системные настройки не менялись. Следующий шаг для полной матрицы — отдельно provisioned и идентифицированная disposable Windows VM без сети и writable host shares (либо provisioning при явной авторизации), затем ingress/egress, DNS, UDP и IPv6 с host positive controls. Текущий MXC IPv4 loopback result остаётся ограниченным исследованием, source execution остаётся **Blocked**.

Повтор 2026-11-15: полный Release EXT01 scripted suite прошёл; реальные pins сверены перед проверками. Slang `0.3.1+2ad996f` повторил только version probe в AppContainer, Yosys `0.70+368` повторил blocked suite с fixed `.ys` positive marker и prelaunch отказом той же source action. Это не проверка чтения source в disposable boundary, не снимает outside-read counterexamples и не закрывает matrix. Точные команды и hashes записаны в implementation note.

Дополнительный differential rerun 2026-11-15 на тех же фактических pins воспроизвёл decisive outside-read counterexamples с положительными controls: host и staged include controls сработали, затем оба pinned tool прочитали AAP-readable внешний include внутри AppContainer. Slang direct/hardlink/8.3/junction controls denied; device-path кейс остался inconclusive по причине host-resolution failure. Эти сценарии подтверждают, что gate должен оставаться **Blocked**; они не квалифицируют disposable boundary. Подробности и фактические exit codes (2 — ожидаемый probe marker о boundary failure) добавлены в evidence.

Независимый reviewer повторил оба differential probe после этого запуска: совпали pin hashes, host/stage positives и оба подтверждённых AppContainer outside-read отказа; процессных и Temp leftovers от повторов не обнаружено. Это независимое повторение подтверждает проблему AppContainer и точность ограничений, но не выполняет review новой disposable boundary, поскольку она недоступна.

Повтор lifecycle/recovery 2026-11-15: fixed JobMemoryLimit fixture с точным SHA снова прошёл полный shared AppContainer/Job Object suite: host allocation/wait/flood positives, memory/output caps, deadline и caller cancellation, post-create/owner crash, invalid journals и partial-stage recovery при сохранении unrelated sentinels. Harness exit 0; журнал очищен, но ранее оставшийся пустой `cw-job-memory-xqtyo04b.suh` и старые MXC/race artifacts сохраняются и не считаются cleanup pass. Это lifecycle evidence для one-shot AppContainer, не disposable guest qualification; source execution остаётся **Blocked**.
