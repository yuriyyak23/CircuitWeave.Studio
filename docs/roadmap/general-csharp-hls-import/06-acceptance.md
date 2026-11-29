# Фаза 6. Порядок поставки и минимальные проверки

| Поставка | Код и видимый результат | Условие перехода |
|---|---|---|
| A. Core и publication | Реализованы versioned capture/request/receipt, producer и publication contracts. Prepared-capture publication с Sources, HWIR и candidate RTL открыта в одном snapshot штатным loader/UIv2 | **Частично подтверждена.** Повторить по новой Core route после обновления locked runtime; текущий prepared-capture результат не доказывает свежий wizard run |
| B. Мастер | Реализованы UIv2 coordinator и pinned hosts, approval, leases, ext4 output staging и receipt admission. Capture проекта с пробелами проходит; route останавливается на устаревшей проверке v2 runtime (`CWHLS4001`) | **Открыта.** Републиковать/закрепить исправленный Core route runtime, затем завершить live wizard run, refusal/cancel с сохранением last-good и loader open |
| C. Покрытие проекта | Root inventory, per-root причины, multi-root publication/switching и точные endpoint readers уже есть; analyzer-bearing ProjectReference остаётся fail-closed ограничением | **Частично подтверждена.** Проверить на свежей wizard publication; расширение graph contract не входит в текущую приёмку |
| D. Расширение C# профиля | Дальнейшие типы/операции, project references, clock/reset/state/memory требуют отдельных Core profile/frontend/backend контрактов | **Будущее расширение.** Не блокирует узкий текущий wizard путь |
| E. Физический этап | UI может вызывать явные действия только с publication-bound RTL/top/target/constraints/library | **Закрыта до контрактов.** Нужен точный RTL/top и все target-bound companions; Candidate RTL не открывает Stage 8 |

Эта таблица теперь фиксирует остаточную приёмку, а не исходный план реализации. Не маркировать полный solution поддержанным: route v1 отказывает для analyzer-bearing ProjectReference nodes, а текущий live wizard run ещё не выпущен через исправленный pinned runtime.

Первый fixture — комбинаторный root с помощником из другого файла и неприменимым C# типом. Второй — независимый проект на том же контракте с несколькими корнями. Добавить тактовый пример при расширении профиля. Реальный `emu8080.Core` использовать для проверки общего discovery и диагностик. Фиксированный `ADD sum9` оставить рабочим контрольным примером и не использовать как критерий общего импорта.

В каждой поставке достаточно целевой сборки изменённых проектов, одной положительной ручной или CLI проверки и одного отрицательного сценария для главного риска изменения. Для B это отмена или отказ с сохранением последнего принятого снимка, для C это неизвестный или неоднозначный корень, для D это неподдержанная форма новой конструкции. В отчёт занести команду, ревизию и результат. Большие нагрузочные прогоны, автоматизация native UI и независимое доказательство эквивалентности планируются отдельно, если появится конкретная потребность. Статус Candidate сохраняется до наличия отдельного проверенного основания.
