# UX04 — HWIR/Architecture Visual Graph, Hierarchy и Table

> **Состояние:** план / задачи не выполнены. **Приоритет:** P0. **Тип поставки:** отдельный небольший PR. **Владение:** исключительно `src/CircuitWeave.Studio.WinUI/**`. 
> **Независимость:** пакет можно реализовывать отдельно при сохранении текущих public contracts. Если иной UX-пакет отсутствует, использовать существующий UI как fallback.

## Цель и результат
Сделать структуру аппаратуры наглядной через разные режимы Graph / Hierarchy / Table, не превращая UI в аппаратный frontend.

## Привязка к коду (`master` на дату аудита)
- `Components/HwirGraphPanel.cs (82 строки; выбор ComboBox и пагинация edges)`
- `Components/ExternalTools/YosysConnectivityView.cs`
- `Components/WorkbenchContent.cs (Architecture cards)`

## Выявленные проблемы, закрываемые фазой
- HWIR представлен списками и ComboBox, а не графическим полотном.
- Отсутствует удобная навигация по связям и большие графы перегружают дерево.
- Нельзя подменять структурное graph view выдуманным schematic/RTL mapping.

## Независимый пул UX-задач
- [ ] **UX-067** — Разработать интерактивный graph canvas по существующему StudioGraphSnapshot.
- [ ] **UX-068** — Реализовать pan/zoom мышью и клавиатурой с bounded transform.
- [ ] **UX-069** — Добавить Fit Graph/Fit Selection без пересоздания snapshot.
- [ ] **UX-070** — Добавить minimap для ограниченного видимого подграфа.
- [ ] **UX-071** — Поиск должен выбирать узел и центрировать его в видимой области.
- [ ] **UX-072** — Подсвечивать реальные incoming/outgoing edges selected node.
- [ ] **UX-073** — Добавить fan-in/fan-out focus без предположений о HDL-семантике.
- [ ] **UX-074** — Отличать визуальные типы arithmetic/control/memory/register/port, неизвестные типы маркировать.
- [ ] **UX-075** — Сворачивать модульные группы в UI-only projection.
- [ ] **UX-076** — Поддерживать group by module/kind/instance.
- [ ] **UX-077** — Фильтровать связи только выбранного node.
- [ ] **UX-078** — Позволить управлять глубиной локального neighbourhood.
- [ ] **UX-079** — Добавить отдельный список unresolved/ambiguous connections, без искусственных рёбер.
- [ ] **UX-080** — Реализовать Outline mode для больших графов.
- [ ] **UX-081** — Переключать Graph / Table без потери selection и фильтров.
- [ ] **UX-082** — Показывать опубликованную битность портов и рёбер только если она известна.
- [ ] **UX-083** — Обеспечить детерминированное UI layout модулей независимо от физического размещения.
- [ ] **UX-084** — Проверять snapshot revision перед применением selection от canvas.
- [ ] **UX-085** — Добавить экспорт только изображения текущего визуального вида с пометкой UI projection.
- [ ] **UX-086** — Добавить read-only структурный отчёт/печать без изменения исходных артефактов.

## Технические задачи реализации
- [ ] Первый renderer — bounded WinUI Canvas/Shapes; внешние Graphviz/ROHD assets подключать только через уже квалифицированный безопасный импорт.
- [ ] Для >= тысячи узлов показывать сначала module hierarchy, затем выбранный module/local cone; не создавать глобальные 100k элементов.
- [ ] Отделить graph layout (UI projection) от hardware/RTL semantics, tool verification и physical placement.
- [ ] Все edge kinds и signatures брать из StudioGraphSnapshot; некорректные endpoints показывать как missing/unresolved.
- [ ] Сохранить переход в Inspector и стандартный список связей как fallback.

## Приёмка и регрессии
- [ ] Выбор узла, pan/zoom, Fit, Graph/Table работают без нового tool launch или компиляции.
- [ ] Граф остаётся отзывчивым на больших опубликованных snapshots в пределах budget.
- [ ] Missing/ambiguous edges не создают ложную wiring визуализацию.
- [ ] Старые project/graph smoke и выбор при watcher refresh не регрессируют.
- [ ] `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64` на подходящем Windows/.NET 11 host; результат записать в PR.
- [ ] Проверить navigation/load-gate smoke там, где пакет затрагивает их, и выполнить UI keyboard/DPI/manual smoke; не считать непроведённый GUI тест пройденным.
- [ ] PR diff содержит исходные изменения **только внутри WinUI**; опубликованные файлы/другие проекты/схемы/EDA tools не изменены.

## Инварианты и запреты
- WinUI 3 + Microsoft.UI.Reactor сохраняются, новые элементы используют Reactors components или локальные WinUI adapters.
- `StudioWorkspaceSession` и immutable published artifacts — только чтение; не писать в HDL/HWIR/RTL/VCD/evidence.
- Не выполнять tool/IO в `Render()`, не обходить approval, provider registry, sandbox или текущие source-execution blocks.
- `NotRun`, `Unqualified`, `StructuralOnly`, `Blocked`, `Stale` не объявляются `Verified`.
- Rollback — удаление/отключение локального WinUI feature без необходимости отката других проектов.

## Выходные артефакты PR
Изменённый UI + проверенные screenshots/видео с реальными и пустыми данными + результаты smoke/build + текст о границах реализации. Этот Markdown — спецификация будущего пакета, не утверждение о выполнении.

## Дополнительные задачи: Traceability · Evidence · Intelligence (15.11.2026)

> Дополнение к существующим UX-ID, без перенумерации. UI-only scope; при отсутствии producer/Contracts или разрешённого native API оставить `Blocked (outside UI scope)` и реализовать безопасный read-only fallback.

- [ ] Помечать canvas как structural HWIR projection, не schematic netlist или physical layout; layout/grouping не создают hardware edges.
- [ ] Инспекция ребра показывает тип, endpoints, известную битность и artifact identity; UI fan-in не является аппаратным proof.
- [ ] Cross-highlight в RTL/waveform/physical открывается только по admitted relation; Graphviz/ROHD SVG не источник mapping.
- [ ] **Отрицательная приёмка:** одинаковые имена при чужом digest, stale snapshot и недоступный exact relation не дают ложный cross-probe/Verified; зафиксировать `UI implemented`, `Windows QA`, `upstream Blocked`, `NotRun` раздельно.

См. [общий аудит](TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md).
