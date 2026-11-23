# Пассивная проверка профиля Tool Center

`ToolCenterWorkspacePage` показывает объявленные профилем исполняемые файлы и runtime pins. `PassiveToolProfile` отвечает за отображение результата пассивной проверки и переиспользует загрузку настроек и контракты ToolProviders.

Путь, объявленная версия и SHA дают сведения о выбранном профиле. При изменении настроек прежний результат инспекции теряет актуальность. Разрешение запуска должно выдаваться утверждённым host с отдельным одноразовым согласием пользователя.

Выбор профиля в Tool Center сохраняет только полностью квалифицированный путь
`external-tools.local.json` как локальную недоверенную подсказку. Pins, approval
и runtime qualification не сохраняются. Если запись preferences отказала,
инспекция выбранного пути возможна только в текущей сессии; интерфейс сообщает
о неудаче, а прежний сохранённый путь остаётся на диске. Проверки picker cancel,
валидации имени, round-trip и write failure входят в UIv2 smoke. Нативно на
Windows x64 выбран тот же ранее сохранённый профиль; preferences сохранили
язык/тему/плотность и путь. После перезапуска Tool Center загрузил профиль как
`Configured / TOOL_PROFILE_CONFIGURED_NOT_APPROVED`, 10 pins, approval
`NotRun`, `HostAvailable: 0`. Cancel, отказ доступа к preferences и другие
пути в native UI не проверялись; inspection SHA и запуск процесса не выполнялись.

Оставшаяся работа и критерии описаны в [плане TOOLS](../strategy/migration/PLAN_UXV2-TOOLS.md).

## Локальная сверка профиля и отчётов

Сохранённый профиль содержит 10 pins. У всех 10 EXE совпали SHA-256. В семи runtime-секциях совпали все 656 записей, включая 330 GTKWave. Счётчик Tool Center теперь показывает 64 записи отчёта отдельно от 12 со статусом downloaded и 47 со статусом error. Остальные 5 имеют статусы bundled или manual. Отчёт установки содержит 19 деклараций. Файлы EQY, MCY, SBY и Python EDA существуют, но у них нет отдельных pins в активном профиле. Версии и замыкание runtime запуском не проверялись. HostAvailable остаётся 0.

## Passive inventory recheck · current local profile (23.11.2026)

The current UI preferences still select an existing local profile (10 pins).
Read-only SHA-256 comparison confirmed all 10 executable pins match their files
and all 656 file entries in seven typed runtime sections exist and match their
profile hashes: GTKWave 330, Yosys 9, CIRCT 11, CIRCT firtool 11, vvp 7,
Verilator 245, and Icarus 43. The installation report parses 19 declarations;
eight directly corresponding profile pins match declared version and path.
GTKWave and vvp are represented as runtime pins derived from the OSS CAD Suite,
not separate installation-report declarations. Most Windows file-version
resources are absent or non-informative; no `--version` probe or tool launch
was performed. This verifies only the selected snapshot bytes against its local
profile pins. It does not establish publisher authenticity, complete dynamic
loader closure, a correct runtime in all future states, source execution safety,
host approval or a production boundary. `HostAvailable`/approval remain 0/NotRun.
