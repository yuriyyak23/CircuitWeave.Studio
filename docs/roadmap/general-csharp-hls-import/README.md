# Общий импорт C# HLS в CircuitWeave Studio

Пользователь выбирает C# решение или проект, конфигурацию и профиль HLS. После явного запуска общий producer обрабатывает все аппаратные корни выбранного снимка. Studio открывает одну публикацию с исходниками, диагностикой, HWIR и доступным RTL. Неподдержанные корни остаются видны с причинами. Исходники Golden C# используются как входные данные, аппаратное намерение хранится отдельно в принадлежащих CircuitWeave companion-классах и конфигурации.

| Репозиторий | Работа |
|---|---|
| `C:\Users\Yuriy\Desktop\CircuitWeave-main` | Профиль и companions, захват C# compilation, общий CLI producer, Roslyn admission и lowering, RTL, публикация |
| `C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main` | Мастер, запуск через изолированный host, приём результата через штатный loader, переходы между этапами |
| `C:\Users\Yuriy\Desktop\HybridCPU Compilers` | Переиспользование готового inventory/capture при наличии совместимого контракта. Изменения только при выявленном пробеле в общем интерфейсе |

Срез аудита обновлён 29.11.2026. Актуальные ревизии и грязные рабочие деревья проверяйте непосредственно перед изменениями; номера из исходных фаз ниже исторические и не служат базой реализации. Общий маршрут уже частично подключён в UIv2/ToolProviders. Полный live маршрут мастера пока заблокирован: локальный pinned generator-route runtime отстаёт от параллельной правки Core и отказывает на проверке вложенности SDK/runtime (`CWHLS4001`).

| Фаза | Основной результат |
|---|---|
| [01. Профиль и companions](01-profile-and-companions.md) | Первый профиль с параметрами, которые producer может определить однозначно |
| [02. Снимок проекта](02-project-capture.md) | Точные C# inputs и ссылки, доступные общему frontend |
| [03. Frontend](03-frontend.md) | Поиск корней, обработка их зависимостей, lowering доступных конструкций и диагностика остальных |
| [04. Публикация](04-publication.md) | Одна публикация для Sources, HWIR и SystemVerilog |
| [05. Мастер и host](05-host-wizard.md) | Явный запуск общего producer и открытие результата |
| [06. Порядок поставки](06-acceptance.md) | Рабочие инкременты, условия перехода и минимальные проверки |
| [07. HardwareBridge](07-hardwarebridge.md) | Границы переиспользования общих средств захвата и адаптера 8080 |

**Текущий статус.** Core producer, versioned capture/request/receipt и Studio wizard host/coordinator уже реализованы в рабочих деревьях; passive draft остаётся отдельным режимом. Studio ранее открыла подготовленную publication с Sources, HWIR и candidate RTL в одном snapshot через UIv2 и штатный loader. Это подтверждает consumer/publication путь, но не завершает новый live project wizard route: capture теперь проходит через WSL ext4 output staging, после чего закреплённый route runtime v2 отказывает `CWHLS4001`. Обновить runtime lock/profile из исправленной Core route script и повторить полный live проход с путём, содержащим пробелы, отказом/отменой и открытием новой публикации. Intel 8080 ADD sum9 остаётся отдельным HWIR-only candidate.

Поддержка полного solution не подразумевается: root route принимает ограниченный проектный граф, а analyzer-bearing ProjectReference пока отказывается. Stage 8 остаётся закрытой до publication с точным RTL/top, target, constraints и библиотекой.

Страницы фаз являются планом остаточной работы и фиксируют проверенные факты отдельно от условий завершения. Статусы вида Candidate/StructuralOnly не означают hardware qualification. Без точных публикационных артефактов RTL/top и target-bound constraints/library стадия Physical Design остаётся закрытой.
