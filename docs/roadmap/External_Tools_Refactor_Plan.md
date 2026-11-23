# Внешние инструменты в UIv2

UIv2 показывает локальный профиль и pins через пассивный Tool Center. Проверка 23.11.2026 зафиксировала 12 download records, 19 installation declarations, 10 executable pins и 656 совпадающих объявленных runtime pins. HostAvailable был 0. Это результаты для конкретной машины и профиля. Проверка CLI-версий, loader closure и approved launch остаётся открытой. [Результаты и wiring](../../src/CircuitWeave.Studio.UIv2/docs/implementation/UXV2_TOOLS_PASSIVE_PROFILE.md).

1. Проверять selected profile, чистый первый запуск, missing/stale pins, ACL, runtime DLL и несовпадающую версию. Download, extracted и configured имеют отдельные статусы.
2. Подключать только существующий approval host после проверки boundary. Действие пользователя выдаёт одноразовое согласие для конкретной pinned identity и операции. Проверить отказ, timeout, отмену и очистку.
3. GTKWave открывает трассу известного происхождения. Sample обозначается явно. Сохранить VCD fallback. UIv2 уже имеет явный запуск закреплённого Graphviz; bounded render и native UI acceptance остаются открытыми. Yosys JSON остаётся доступен как пассивный формат. Сроки и остальная очередь ведутся отдельно. [Очередь интеграции](External_Tools_Integration_Queue.md).
4. Slang/Yosys на исходниках остаются Blocked до выполнения отдельного security gate. WSL допустим для утверждённого Windows-hosted workflow. [Изоляция](external-tools-isolation-evidence/README.md).

Развивать сценарии и проводить native acceptance в UIv2. [План Studio](Studio_Refactoring_Plan.md) · [План Tool Center](../../src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_UXV2-TOOLS.md).

## Локальная профильная проверка · 2026-11-23

Команда `dotnet run --project tests/CircuitWeave.Studio.ToolProviders.Smoke/CircuitWeave.Studio.ToolProviders.Smoke.csproj --no-restore -- --validate-profile "$env:LOCALAPPDATA\CircuitWeaveStudio\external-tools.local.json"` завершилась exit 0. Все 10 локально объявленных executable прошли SHA-256 + native x64 PE recheck; также совпали объявленные runtime maps GTKWave, Yosys, CIRCT/firtool, Icarus/vvp и Verilator, а startup loader не нашёл ошибку pins/profile. Проверка читала пользовательский профиль и файлы; executable/version probes и EDA запускались **не**. Объявленные версии не являются проверенной CLI-совместимостью; HostAvailable, ACL, publisher identity, clean first-run и approval launch остаются отдельными gates. Профиль пользователя не изменялся.

## Graphviz host-path recheck · 2026-11-23

`dotnet run --project tests/CircuitWeave.Studio.GraphLayout.Smoke/CircuitWeave.Studio.GraphLayout.Smoke.csproj --no-restore` passed. The “native fixture” is the test apphost emulating fixed `-V`/`-Tsvg`; it is not an installed Graphviz binary. EXT10's 76 fake-runner assertions also pass. UIv2 now has a `GraphvizApprovedHost` caller on the explicit `Run pinned Graphviz once` gesture; the action requires a current publication and inspected executable/runtime pins, and the HWIR component identity invalidates a candidate on profile change. Native acceptance is tracked in [technical debt](../technical-debt/TODO.md). Actual Graphviz render, current CLI version, and native UI/process cleanup remain `NotRun`.

## Profile and physical-tool pin recheck · 2026-11-23

Repeated the documented passive profile command against the current per-user profile:
`dotnet run --project tests/CircuitWeave.Studio.ToolProviders.Smoke/CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Release --no-restore -- --validate-profile <local-profile>`.
It exited 0: all 10 declared executable pins matched SHA-256 and native x64 PE inspection, and the configured GTKWave, Yosys, CIRCT/firtool, Icarus/vvp and Verilator runtime maps matched their current files. The command explicitly reports no executable launch; it does not run `-V` probes or qualify CLI behavior. The declared tool IDs contain no OpenROAD or OpenSTA, so the current machine has no selected/pinned physical executable through this profile. This is an additional S08 readiness gate alongside the absent Core physical publication and reviewed secure input broker. No user profile was modified; no executable was launched.

## GTKWave host/UI wiring audit · 2026-11-23

The host layer and UIv2 workflow are now connected. `SimulationWorkspacePage` offers a prepare-only byte-bound preview and a separate explicit open action; the selection is bound to the accepted session/revision, unique artifact ID/SHA and inspected GTKWave profile/runtime identity. The embedded VCD fallback remains available. UIv2 pure smoke and the host fake-runner regression pass; native keyboard/UIA/DPI and installed viewer process cleanup remain `NotRun` in [technical debt](../technical-debt/TODO.md#uiv2-td-05--gtkwave-handoff-in-uiv2-simulation). No viewer was launched in this iteration.
