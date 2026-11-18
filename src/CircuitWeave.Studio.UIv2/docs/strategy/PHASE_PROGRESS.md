# UIv2 · состояние реализации и приёмки

Срез `master` `73a0b95a6c4159769ece34ffd6dfcd19f076c3c2`. PR #39–#73 объединены. Статус исходников отделён от результата Windows и независимой проверки аппаратуры.

| Область | Реализация на master | Открытые границы |
|---|---|---|
| Shell / Docs | Меню, TabView, точные artifact tabs/split, MRU/layout, перетаскивание панелей (#54), согласование порядка вкладок после drag (#55). | Native focus, DPI, UIA и малые окна. |
| Settings / Welcome | Локальные настройки и Recent-6, guided tasks для Sources/HWIR/VCD (#58) и RTL/Evidence/Physical (#68), отмена запоздалого picker (#59). | Watcher, согласованность инспекции Settings и Tool Center, native ACL. |
| Compare / Trace | Независимые публикации, Unmapped paging (#50), фильтр статусов и изоляция ревизий (#52), проверенный F12. | Typed cross-snapshot и source→RTL relation. |
| S01 Sources | Захваченные исходники, file tabs и exact partial declaration navigation (#53) и пагинация опубликованных зависимостей (#70). | Nested/source reachability и producer Roslyn identity. |
| S02 Bindings | Manifest/lock matrix, passive CSR, хеши источника и инструментов, точное run HWIR (#64). | Typed RDL/FuseSoC, resolver и qualification. |
| S03 HWIR | Ограниченный граф, SHA-bound source map, все узлы текущего окна в hierarchy paging (#66). | Нативные измерения графа и semantic cross-probe. |
| S04 Optimization | MLIR preview/search, сравнение двух самостоятельных captures и swap (#61). | Producer pass journal и часы выполнения. |
| S05 RTL | SystemVerilog и netlist inspection, поиск/пагинация диагностики (#63). | Producer SHA/span и native large-file QA. |
| S06 Simulation / Retire | Индекс VCD и копирование ограниченных переходов (#62), открытие страницы закреплённого сигнала (#72), trace-local sequence ordering (#51). | Export, нативная производительность и typed clock/lane correspondence. |
| S07 Verification | Evidence Matrix, scoped причины Blocked/NotRun (#56), ограниченное копирование диагностики (#60). | Отдельная verification authority и witness scope. |
| S08 Physical / Analytics | Пассивные prerequisites, условный EXT13 и scoped сводка (#65), UI-derived аналитика с разбиением HWIR по типам узлов (#69). | Producer target/corner/constraints/units scope и signoff. |
| Tools / Review / Import | Пассивный Tool Center с пагинацией runtime pins (#67), clipboard preview и сессионные точные закладки (#71), явный local template import. | Host consent, приватный файловый экспорт и native authoring acceptance. |
| QA | Smoke source links (#57) и классификация доступных CI результатов. | Windows build/smoke/native acceptance. |

`Infrastructure/Unknown` применяется к завершившемуся workflow без доступных job steps или логов. [External Tools на исходном master](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44264668828) завершился `failure` без шагов Windows job. Отсутствие наблюдаемого запуска оставляет restore/build/smoke/native `NotRun`. Артефакт или producer PASS сам по себе не дают `Verified`, `Qualified` или signoff.

[Реестр открытых работ](migration/OPEN_ITERATION_REGISTER_2026-11-18.md) · [Планы фаз](migration/README.md) · [Критерии приёмки](ACCEPTANCE.md).
