# UX18 Quality Lab — WinUI-local, частичная реализация

Эта лаборатория тестирует UI, а не hardware. Любая synthetic fixture имеет статус NOT VERIFIED; она не заменяет StudioWorkspaceSession, formal proof или silicon signoff. Никакой файловый артефакт принятого проекта не изменяется.

## Реализованный subset

Debug-сборка содержит кнопку QA Lab в старом toolbar. В ней 13 детерминированных синтетических negative/positive UI примеров, пять текстовых trust states, матрица всех текущих 14 views (включая Traceability, Physical, Engineering Analytics) при сохранении 11 исходных и шесть tiers (0/10/100/884/10k/100k). Отображается максимум 32 строки на страницу: это bounded paging, а НЕ 100k-item virtualization benchmark. В Release ветка маршрутизации и сам компонент исключены #if DEBUG, исходный Workbench и UX00 legacy fallback сохранены.

Параметр --ux18-self-test запускает чисто semantic smoke до загрузки Studio/EDA. Проверяет исходные 11 и все актуальные views, негативные состояния, paging, manual-vs-watcher, cancellation/disposal и SnapshotRevision. Проверка НЕ является Windows GUI acceptance.

Invoke-Ux18WindowsQa.ps1 использует только уже запущенное пользователем приложение по PID, не запускает EDA, не вызывает picker и не читает публикации. Опционально: UI Automation navigation, keyboard-focus sampling, screenshot. Фиксирует реальные DPI/Windows/GPU/пакеты/текстовое масштабирование (если доступно), память RSS/private и ограниченный UIA ControlView node count. Сохраняет JSON со статусами observed/NotRun. PNG создаёт только после явного -CaptureScreenshot -IApproveCaptureOfVisibleContent. Вся телеметрия локальная.

Harness сверяет basename образа процесса с `CircuitWeave.Studio.WinUI.exe`; PID выбран вызывающей стороной и сам по себе не доказывает, кто запустил приложение. `Scenario` — операторская метка: скрипт отдельно проверяет только точную строку `No project`; остальные состояния не подтверждаются автоматически. Имена focus UIA в JSON ограничены 160 символами, управляющие символы и обычные абсолютные пути редактируются. Перед передачей JSON всё равно проверьте его на проектные или пользовательские данные.

Compare-Ux18Screenshots.ps1 сравнивает PNG с tolerance и проверяет совпадение environment fingerprint при наличии пары отчетов; baseline не промотируется автоматически. fixtures/ux18-suite.json декларирует operator matrix, не является source-of-truth для hardware. CI не изменён.

## Проверки: Windows desktop, .NET 11 SDK

Из корня репозитория выполнить:

    dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64
    dotnet run --project src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64 -- --ux18-self-test
    dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release
    powershell -NoProfile -ExecutionPolicy Bypass -File src/CircuitWeave.Studio.WinUI/Qa/Test-Ux18FixtureContract.ps1

Запустить Debug Studio и открыть QA Lab. Для реальной Windows QA требуется вручную запустить Studio, запомнить PID, затем:

    $studioProcessId = (Get-Process -Name CircuitWeave.Studio.WinUI | Select-Object -First 1).Id
    $qa = 'src/CircuitWeave.Studio.WinUI/Qa'
    powershell -NoProfile -ExecutionPolicy Bypass -File "$qa/Invoke-Ux18WindowsQa.ps1" -ProcessId $studioProcessId -Scenario NoProject -Theme System -ExpectedDpiPercent 100 -OutputDirectory "$qa/out" -ExerciseNavigation -ExerciseKeyboard

Для screenshot оператор должен дополнительно подтвердить допустимость содержимого видимого окна и передать оба параметра -CaptureScreenshot -IApproveCaptureOfVisibleContent. Отчёт/PNG находятся только в выбранной локальной папке, не отправляются в репозиторий и не становятся baseline. Сначала проверить, что на экране нет secrets, personal data или других нежелательных строк/путей. Фактическую тему Windows и масштаб выбирают вручную: аргумент -Theme лишь ярлык; observed DPI отдельно проверяется через GetDpiForWindow.

Сравнение двух PNG одной среды (отчёты не более 512 KiB, PNG не более 100 MiB и 16 Mpix; managed DLL и apphost SHA обязательны):

    powershell -NoProfile -ExecutionPolicy Bypass -File "$qa/Compare-Ux18Screenshots.ps1" -BaselinePng '<reviewed.png>' -CurrentPng '<observed.png>' -BaselineReport '<reviewed.json>' -CurrentReport '<observed.json>'

Не использовать одинаковый baseline для разных Windows builds, fonts, GPU/driver, theme, text scale, DPI. Pixel diff не заменяет текстовую проверку trust-state, raw evidence и navigation.

## Что НЕ измеряется этим subset

UIA invoke-only p50/p95 — не фактический input-to-paint. UIA ControlView nodes — не XAML realized elements. RSS/private snapshots — не managed/unmanaged heap accounting. Реальные filter/scroll/canvas-zoom latency, recycling, настоящие 10k/100k data, repeated unmount/memory leaks, native picker, Narrator/Inspect/Insights и полная Windows UI Automation acceptance остаются NotRun до подходящего Windows host, instrumentation и actual snapshots.

Ручная матрица: UX18_REGRESSION_CHECKLIST.md. Статус каждой из 19 задач: UX18_BASELINE_REPORT.md.

## Trial / fallback / rollback

Trial: Debug-only UI и отдельные локальные скрипты; проект не меняется. Fallback: Release показывает прежний Workbench с прежними tabs и UX00 legacy toggle. Rollback: revert только коммиты UX18 и удалить WinUI-local QA файлы и две небольшие вставки в Program/StudioWorkbench. Изменение не требует миграции данных или hardware publications, новых approvals/tools/Contracts.

## Post-merge correction (после PR #21)

Актуальная проверка и подробная матрица 19 задач — [UX18_POSTMERGE_AUDIT_2026-11-15.md](UX18_POSTMERGE_AUDIT_2026-11-15.md). Изменённый `WorkbenchNavigation` теперь содержит 13 основных панелей плюс `Engineering Analytics`; self-test более не ошибается из-за фиксированного числа 11. Matrix CLI и QA Lab используют все 14, сохраняя исходные 11 как контракт.

Выполнить статическую проверку PowerShell source на подходящем PowerShell host:

    powershell -NoProfile -ExecutionPolicy Bypass -File src/CircuitWeave.Studio.WinUI/Qa/Test-Ux18PowerShellParser.ps1

Создать честную 5 × 4 × 4 матрицу screenshot observations (80 ячеек; непроведённое — NotRun):

    powershell -NoProfile -ExecutionPolicy Bypass -File src/CircuitWeave.Studio.WinUI/Qa/Get-Ux18CaptureMatrix.ps1 -CaptureDirectory src/CircuitWeave.Studio.WinUI/Qa/out -OutputJson src/CircuitWeave.Studio.WinUI/Qa/out/matrix.json

Для подтверждённого screenshot comparator обязательно передать оба связанных JSON отчёта, обе PNG, а также `-ReviewedBaseline`, означающий ручной privacy/environment review. Сверяются имя и SHA-256 PNG, SHA-256 apphost EXE и фактической managed-сборки CircuitWeave.Studio.WinUI.dll (не путать неизменный apphost с кодом), версии пакетов, Windows, GPU driver, DPI, HC, theme (operator declared) и scenario. Незаполненные/разные fingerprints дают `NotComparable`, а не PASS. Pixel match всё равно не означает engineering acceptance.

Windows UIA navigation теперь пробует native NavigationView, command palette и legacy button fallback; PASS требует увидеть активный документ, а не лишь исходную навигационную кнопку. Это **UIA-state observation**, не input-to-paint benchmark; Windows GUI всё ещё NotRun в среде исполнителя.
