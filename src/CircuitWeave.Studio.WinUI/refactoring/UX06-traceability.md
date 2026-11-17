# UX06 — Traceability Explorer и source→HWIR→RTL cross-probing

> **Статус:** план, все задачи открыты. **Приоритет:** P0. **Отдельная поставка:** самостоятельный PR; UX-фаза не требует реализации остальных UX-фаз. **Разрешённые изменения:** только `src/CircuitWeave.Studio.WinUI/**`.

## Результат
Превратить центральную концепцию CircuitWeave — достоверное межуровневое сопоставление — в удобное UI-представление.

## Исходные файлы/адаптеры
- `Components/WorkbenchContent.cs (Source Map grouping)`
- `Components/WorkbenchSidePanels.cs (SourceMappedNodes)`
- `Components/WorkbenchNavigation.cs (snapshot-bound selection)`
- `Contracts/Integration/ExactExternalSelectionMapper — внешний read-only API, не изменять`

## Закрываемые проблемы
- Source Map — преимущественно группы карточек.
- Нет единого обзора покрытия mappings и неразрешённых связей.
- Краткая визуальная цепочка C# → HWIR → RTL → ASIC не подтверждает existence of links.

## Независимый чек-лист пользовательского функционала
- [ ] **UX-087** — Построить Traceability Explorer с колонками Source/HWIR/RTL/Physical; недоступные колонки явно показать без связей.
- [ ] **UX-088** — Подсвечивать только точные опубликованные correspondence edges.
- [ ] **UX-089** — Развести Exact/Ambiguous/Unmapped как явные UI statuses, не превращать conjecture в Exact.
- [ ] **UX-090** — Показать missing mapping edges как отсутствующие, а не дорисованные пути.
- [ ] **UX-091** — Добавить Show Origin для выбранного объекта при наличии проверенной привязки.
- [ ] **UX-092** — Добавить Show Related Nodes для существующего bounded relation set.
- [ ] **UX-093** — Группировать mapping по assembly/namespace/module/source file.
- [ ] **UX-094** — Показывать число реально связанных объектов и охваченных partitions.
- [ ] **UX-095** — Открывать опубликованный source file/position при верифицированном location.
- [ ] **UX-096** — Показывать provenance mapping, digest, scope и источник отношения.
- [ ] **UX-097** — Сделать фильтр Unmapped only.
- [ ] **UX-098** — Сделать фильтр Ambiguous only.
- [ ] **UX-099** — Добавить source-to-net и net-to-signal UI при наличии текущих exact mapper results.
- [ ] **UX-100** — Реализовать navigable breadcrumbs Source → HWIR → RTL → selected external view.
- [ ] **UX-101** — Добавить визуальный UI-only diff двух mapping sets без доказательства semantic equivalence.

## Задачи разработки
- [ ] Разделить coverage summary, relation table и detail pane на самостоятельные Reactor components.
- [ ] Запрещено матчить по имени; любые новые типы relations, которых нет в текущем API, остаются NotAvailable.
- [ ] Не менять ExactExternalSelectionMapper/Contracts/producer; получать лишь безопасные published relationship data.
- [ ] Поддержать один ко многим и отсутствие correspondence; paths из source data не открывать автоматически.

## Проверяемые критерии готовности
- [ ] Синтетический пример с совпадающим именем, но чужим digest, не даёт cross-probe.
- [ ] При устаревшем snapshot и новых идентификаторах selection не переносится без проверки.
- [ ] Ambiguous/Unmapped/NotRun всегда видны, без искусственных физических соответствий.
- [ ] Полный source/relationship provenance доступен для просмотра/copy.
- [ ] Release `win-x64` WinUI build с текущими pinned packages и без изменений в остальных проектах.
- [ ] Позитивный/пустой/повреждённый/stale snapshot; UX остаётся read-only.
- [ ] Проверить keyboard, screen reader, light/dark/high-contrast, 100–200% DPI и крупный published dataset на Windows.
- [ ] Зафиксировать фактические тесты и screenshots в отдельном PR; непроведённые проверки оставить непроверенными.

## Неприкосновенные инварианты
- WinUI 3 + Microsoft.UI.Reactor. Существующие Contracts, ToolProviders, Traces, Integration и producer остаются неизменными.
- Никаких `Process.Start`, Roslyn, файловых IO, компиляции, симуляции или hardware mutations внутри Reactor `Render`.
- Только явно проверенные published relations и immutable snapshots; запрет inferred proof и invented cross-probe.
- Не повышать `NotRun` / `Blocked` / `Unqualified` / `StructuralOnly` до `Verified`.
- Никакого обхода one-use consent, tool pins, sandbox; отключённые actions остаются отключёнными.
- Rollback локален WinUI: вернуть предыдущий component/feature flag без изменения данных.

## Дополнительные задачи: Traceability · Evidence · Intelligence (15.11.2026)

> Дополнение к существующим UX-ID, без перенумерации. UI-only scope; при отсутствии producer/Contracts или разрешённого native API оставить `Blocked (outside UI scope)` и реализовать безопасный read-only fallback.

- [ ] У каждой связи отображать endpoint representation, snapshot/artifact SHA, semantic scope и mapping provenance SHA; не путать exact structural relation с независимой proof authority.
- [ ] Отображать 1:N, N:1 и Unmapped/Ambiguous без name-based matching; не выводить транзитивный HWIR→physical путь из несогласованных pairwise relations.
- [ ] Поддерживаемые сейчас `source→yosys-net→waveform-signal` и witness relations показывать отдельно от отсутствующих physical/timing/RC/IR relation kinds; новые contracts не писать в WinUI.
- [ ] Визуализировать coverage с точными denominator и excluded partitions только если данные опубликованы; иначе Coverage Unknown.
- [ ] **Отрицательная приёмка:** одинаковые имена при чужом digest, stale snapshot и недоступный exact relation не дают ложный cross-probe/Verified; зафиксировать `UI implemented`, `Windows QA`, `upstream Blocked`, `NotRun` раздельно.

См. [общий аудит](TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md).
