# UX13 — Виртуализация, rendering budgets и large-data UX

> **Статус:** план, ни один пункт не отмечен выполненным. **Приоритет:** P0. **Форма реализации:** собственный независимый PR. **Кодовая граница:** только `src/CircuitWeave.Studio.WinUI/**`.
> Другие UX-пакеты могут улучшить внешний вид, но отсутствие любого из них не должно блокировать изолированный PR этой фазы: сохранить существующие представления как fallback.

## Цель
Сделать рост данных от десятков до тысяч объектов визуально управляемым, не увеличивая доверительные или I/O лимиты reader.

## Кодовые точки
- `Components/WorkbenchContent.cs (outer ScrollView and nested controls)`
- `Components/WorkbenchSidePanels.cs (ForEach/ToArray inside Render)`
- `Components/HwirGraphPanel.cs`
- `Components/ExternalTools/*.cs (large result previews)`

## Выявленные проблемы
- Большие списки Card/Button создают тяжёлое дерево UI.
- Outer ScrollView может нарушать виртуализацию внутренних списков.
- Пагинация повсеместна, а viewport/focus/filter state часто теряется.

## Независимый пул задач фазы
- [ ] **UX-223** — Использовать virtualized ListView для больших плоских данных.
- [ ] **UX-224** — Использовать virtualized TreeView/lazy tree expansion для больших иерархий.
- [ ] **UX-225** — Отделить immutable view-model projections от item templates.
- [ ] **UX-226** — Избегать отдельной Card на каждую строку крупного набора.
- [ ] **UX-227** — Внедрить progressive disclosure по уровням иерархии и текущему selection.
- [ ] **UX-228** — Создавать только активное view, неактивные тяжёлые views не рендерить.
- [ ] **UX-229** — Отложить тяжёлое построение detail pane до выбора объекта.
- [ ] **UX-230** — Использовать локальные UI-side индексы поиска на принятых snapshots.
- [ ] **UX-231** — Применить bounded debounce к вводу поиска и отменять stale results.
- [ ] **UX-232** — Добавить cancellation для долгих UI-only projections, не изменяя WorkbenchLoadGate.
- [ ] **UX-233** — Сохранять scroll position per tab и snapshot identity.
- [ ] **UX-234** — Сохранять UI filters per tab; при несовместимом snapshot корректно сбрасывать.
- [ ] **UX-235** — Установить render budgets для графов, таблиц и текста с явным truncated message.
- [ ] **UX-236** — Показывать bounded preview с границами, не перезаписывать файлы.
- [ ] **UX-237** — Показывать visible count / total count / filtered count раздельно.
- [ ] **UX-238** — Фильтровать/сортировать локально без модификации published artifacts.
- [ ] **UX-239** — Сохранять focus во время page/filter transitions.
- [ ] **UX-240** — Уменьшить лишние Reactor rerenders, сохранить стабильные WithKey identities.
- [ ] **UX-241** — Отклонять stale UI selections при смене SnapshotRevision.
- [ ] **UX-242** — Профилировать UI thread, layout passes и visual tree на реальных snapshots.

## План реализации
- [ ] Убрать внешнее бесконечное вертикальное ScrollView вокруг виртуализированных ListView; сделать ограниченный viewport.
- [ ] Не увеличивать лимиты StudioWorkspaceLoader/Traces/ToolProviders как «решение» проблемы UI.
- [ ] Параллельную UI-projection строить по immutable snapshot и только после revision check публиковать результат.
- [ ] Отделить benchmarking набора 10/100/1000/10000 rows, 884-node graph, длинного RTL и большого списка findings от producer performance.
- [ ] Не читать файлы и не запускать EDA в Render().

## Definition of Done
- [ ] Таблица из 10k строк не создаёт 10k WinUI children единовременно.
- [ ] Фильтр/скролл сохраняют selection/focus и не блокируют интерфейс сверх измеренного бюджета.
- [ ] Результат поиска старой ревизии не перезаписывает новый snapshot.
- [ ] Зафиксированы p95 UI input latency, размер визуального дерева, RAM и рост ресурсов без выдуманных benchmark claims.
- [ ] На Windows выполнена сборка `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64`; логи приложены к PR.
- [ ] Проверены current/empty/stale/corrupt публикации и UI-only навигация; результаты GUI/manual tests указаны честно.
- [ ] Изменения PR остаются в WinUI, внешние проекты, producer, Contracts, ToolProviders и форматы не тронуты.

## Неизменяемые границы
- Обязательны WinUI 3, Microsoft.UI.Reactor и read-only опубликованные данные.
- Запрещено запускать процессы в `Render()` или обходить signed/approval/sandbox limits.
- Никакого повышения `NotRun`, `Blocked`, `Unqualified`, `StructuralOnly` до `Verified`.
- UI projections могут фильтровать/сравнивать отображение, но не создавать аппаратные факты и не мутировать evidence.
- Feature можно откатить локально до старой панели без изменений остальных проектов.

## Уточнение аудита — реальный viewport и Reactor virtualization

- [ ] Проверить `ListView` / `ItemsRepeater` в pinned Reactor preview.18 и семантику ограничения видимой области через конечную `GridSize.Star`/размеры viewport.
- [ ] `ItemsRepeater` не содержит собственной прокрутки; использовать bounded ScrollViewer. Для `ListView` исключить внешний unlimited `ScrollView` и auto-sized rows.
- [ ] Измерять **реализованные** WinUI elements и retained objects после прокрутки, а не только число immutable data items; recycling должен реально работать.
- [ ] Не смешивать load-time parser budgets и UI rendering budgets. Нельзя повышать лимиты `StudioWorkspaceLoader` ради демонстрации UI.
- [ ] Сверять метрики с native WinUI guidance, не декларировать p95 и RSS без измерений.

Источник: https://learn.microsoft.com/en-us/windows/apps/develop/performance/optimize-gridview-and-listview

## Дополнительные задачи: Traceability · Evidence · Intelligence (15.11.2026)

> Эти критерии уточняют приёмку имеющихся UX-ID, не создают новых идентификаторов. Только WinUI/read-only UI projection: отсутствие upstream data, native approval или qualified evidence остаётся `Blocked (outside UI scope)`.

- [ ] При bounded virtualization показывать total/filtered/rendered count и scope/partition; скрытый элемент нельзя трактовать как отсутствие findings.
- [ ] Exact selection search должен охватывать выбранный admitted index либо показывать `partial coverage`, не создавать 100% traceability из viewport sampling.
- [ ] Async cross-probe/cache keyed по snapshot revision и relation provenance digest; результат старого project switch никогда не применим к новому.
- [ ] **Отрицательная приёмка:** чужие digests, отсутствие источника, stale scope, missing units и необоснованный вывод `Verified` не проходят; результаты Windows QA и upstream limitations фиксировать отдельно.

См. [общий аудит](TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md).
