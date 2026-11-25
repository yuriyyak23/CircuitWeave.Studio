# UIv2 · состояние реализации и приёмки

> Актуальная реализация и native acceptance ведутся в [STATUS](../../../../docs/current/STATUS.md). Эти материалы описывают дизайн и историю фаз. Stage 8 включает report previews и отдельные pinned WSL experiments с unqualified результатами. Полная физическая публикация и signoff требуют [отдельной приёмки](../../../../docs/current/BLOCKERS.md).

Матрица ниже описывает базовую поставку UIv2. Последующие изменения и открытые критерии ведутся в [плане модернизации Studio](../../../../docs/roadmap/Studio_Refactoring_Plan.md).

| Область | Реализация на master | Открытые границы |
|---|---|---|
| Shell / Docs | Меню, TabView, точные artifact tabs/split, MRU/layout, перетаскивание панелей (#54), согласование порядка вкладок после drag (#55). | Native focus, DPI, UIA и малые окна. |
| Settings / Welcome | Локальные настройки и Recent-6, guided tasks для Sources/HWIR/VCD (#58) и RTL/Evidence/Physical (#68), отмена запоздалого picker (#59) и единый снимок профиля в Tool Center (#75). | Watcher, native picker/ACL и локализация. |
| Compare / Trace | Независимые публикации, Unmapped paging (#50), фильтр статусов и изоляция ревизий (#52), индекс и проверка дубликатов для F12 (#86). | Typed cross-snapshot и source→RTL relation. |
| S01 Sources | Захваченные исходники, file tabs и exact partial declaration navigation (#53) и пагинация и поиск по опубликованным зависимостям (#70, #78). | Nested/source reachability и producer Roslyn identity. |
| S02 Bindings | Manifest/lock matrix, passive CSR, хеши источника и инструментов, точное run HWIR (#64). | Typed RDL/FuseSoC, resolver и qualification. |
| S03 HWIR | Ограниченный граф, SHA-bound source map, все узлы текущего окна в hierarchy paging (#66), прямой переход к окну графа (#87). | Нативные измерения графа и semantic cross-probe. |
| S04 Optimization | MLIR preview/search, сравнение двух самостоятельных captures и swap (#61). | Producer pass journal и часы выполнения. |
| S05 RTL | SystemVerilog и netlist inspection, поиск/пагинация диагностики (#63) и пагинация портов Yosys (#84). | Producer SHA/span и native large-file QA. |
| S06 Simulation / Retire | Индекс VCD и копирование ограниченных переходов (#62), открытие страницы закреплённого сигнала (#72) и копирование статического SVG выбранного сигнала (#79), навигация и масштабирование по маркерам A/B (#81), упорядочивание и точный поиск sequence внутри одного документа Retire (#51, #85). | Файловый экспорт, нативная производительность и typed clock/lane correspondence. |
| S07 Verification | Evidence Matrix, scoped причины Blocked/NotRun (#56), ограниченное копирование диагностики (#60). | Отдельная verification authority и witness scope. |
| S08 Physical / Analytics | Пассивные prerequisites, условный EXT13, scoped сводка (#65) и A/B-таблица всех совместимых агрегатов (#77), UI-derived аналитика с разбиением HWIR по типам узлов (#69) и объявлений VCD по разрядности (#83). | Типизированные данные по путям для гистограммы Timing, producer scope и signoff. |
| Tools / Review / Import | Пассивный Tool Center с пагинацией runtime pins (#67), clipboard preview и сессионные точные закладки с редактируемыми заметками (#71, #76), повторная проверка каталога и ограничение имён при локальном импорте (#74). | Host consent, приватный файловый экспорт и native authoring acceptance. |
| QA | Smoke source links (#57) и классификация доступных CI результатов. | Windows build/smoke/native acceptance. |

`Infrastructure/Unknown` применяется к завершившемуся workflow без доступных job steps или логов. [External Tools на исходном master](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44309604736) завершился `failure` без шагов Windows job. Отсутствие наблюдаемого запуска оставляет restore/build/smoke/native `NotRun`. Артефакт или producer PASS сам по себе не дают `Verified`, `Qualified` или signoff.

[Реестр открытых работ](migration/OPEN_ITERATION_REGISTER_2026-11-18.md) · [Планы фаз](migration/README.md) · [Критерии приёмки](ACCEPTANCE.md).

Локальная итерация 18.11.2026: S06 добавляет сохранение ограниченного CSV/SVG выбранного сигнала; UIv2 Debug build PASS (77 warnings), UIv2 smoke PASS (829 проверок). Native picker, GUI и accessibility — NotRun. Детали и ограничения — [план S06](migration/PLAN_S06-SIMULATION.md), [единая очередь](migration/OPEN_STUDIO_QUEUE_2026-11-18.md).
