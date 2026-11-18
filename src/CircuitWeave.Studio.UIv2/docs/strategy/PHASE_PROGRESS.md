# UIv2 · состояние реализации и приёмки

Срез `master` `59eed68bf8611a547c9904bc1b3808b7763ccafa`. PR #39–#66 объединены. Статус исходников отделён от результата Windows и независимой проверки аппаратуры.

| Область | Реализация на master | Открытые границы |
|---|---|---|
| Shell / Docs | Меню, TabView, точные artifact tabs/split, MRU/layout, перетаскивание панелей (#54), согласование порядка вкладок после drag (#55). | Native focus, DPI, UIA и малые окна. |
| Settings / Welcome | Локальные настройки и Recent-6, guided tasks для Sources/HWIR/VCD (#58), отмена запоздалого picker (#59). | Остальные guided tasks, watcher и native ACL. |
| Compare / Trace | Независимые публикации, Unmapped paging (#50), фильтр статусов и изоляция ревизий (#52), проверенный F12. | Typed cross-snapshot и source→RTL relation. |
| S01 Sources | Захваченные исходники, file tabs и exact partial declaration navigation (#53). | Nested/source reachability и producer Roslyn identity. |
| S02 Bindings | Manifest/lock matrix, passive CSR, хеши источника и инструментов, точное run HWIR (#64). | Typed RDL/FuseSoC, resolver и qualification. |
| S03 HWIR | Ограниченный граф, SHA-bound source map, все узлы текущего окна в hierarchy paging (#66). | Нативные измерения графа и semantic cross-probe. |
| S04 Optimization | MLIR preview/search, сравнение двух самостоятельных captures и swap (#61). | Producer pass journal и часы выполнения. |
| S05 RTL | SystemVerilog и netlist inspection, поиск/пагинация диагностики (#63). | Producer SHA/span и native large-file QA. |
| S06 Simulation / Retire | Индекс VCD и копирование ограниченных переходов (#62), trace-local sequence ordering (#51). | Export, нативная производительность и typed clock/lane correspondence. |
| S07 Verification | Evidence Matrix, scoped причины Blocked/NotRun (#56), ограниченное копирование диагностики (#60). | Отдельная verification authority и witness scope. |
| S08 Physical / Analytics | Пассивные prerequisites, условный EXT13 и scoped сводка (#65), UI-derived analytics. | Producer target/corner/constraints/units scope и signoff. |
| Tools / Review / Import | Пассивный Tool Center, clipboard preview сравнения, явный local template import. | Host consent, bookmarks и native authoring acceptance. |
| QA | Smoke source links (#57) и классификация доступных CI результатов. | Windows build/smoke/native acceptance. |

`Infrastructure/Unknown` применяется к завершившемуся workflow без доступных job steps или логов. [External Tools на исходном master](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44219228753) завершился `failure` без шагов Windows job. Отсутствие наблюдаемого запуска оставляет restore/build/smoke/native `NotRun`. Артефакт или producer PASS сам по себе не дают `Verified`, `Qualified` или signoff.

[Реестр открытых работ](migration/OPEN_ITERATION_REGISTER_2026-11-18.md) · [Планы фаз](migration/README.md) · [Критерии приёмки](ACCEPTANCE.md).
