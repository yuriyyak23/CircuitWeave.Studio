# UX17 — Engineering Analytics & Structured Data Visualizations

> **Статус:** новый план по результатам аудита 15.11.2026; все задачи открыты. **Приоритет:** P1. **Независимый scope:** только `src/CircuitWeave.Studio.WinUI/**`. Не менять другие проекты, `master` и аппаратные артефакты в рамках реализации фазы.

## Цель и пользовательская ценность
Структурировать численные данные разных видов (графы, проверки, временные сигналы, timing, power, PPA), сохраняя строгие единицы и источники.

## Привязка к актуальным исходникам
- `WorkbenchContent.cs: architecture counts, diagnostics/verification pages`
- `PhysicalReportProjection.cs: read-only external report API, без изменений`
- `Components/ExternalTools/VeribleLintPanel.cs, FormalReportPanel.cs, PeakRdlDumpPanel.cs`

## Независимые задачи фазы (18)
- [ ] **UX-297** — Сделать Overview Dashboard с data availability по типам артефактов и declared completeness.
- [ ] **UX-298** — Добавить плотные KPI tiles с hover provenance и ссылкой на исходную строку/артефакт.
- [ ] **UX-299** — Создать столбчатую диаграмму распределения node kinds по текущему StudioGraphSnapshot.
- [ ] **UX-300** — Показывать histogram signal width only when published widths are available.
- [ ] **UX-301** — Построить bounded diagnostics severity distribution по уже импортированным findings.
- [ ] **UX-302** — Создать read-only table/pivot по number of declarations, dependencies, source artifacts.
- [ ] **UX-303** — Ввести визуальную матрицу наличия source / HWIR / RTL / waveform / evidence / physical по snapshot.
- [ ] **UX-304** — Создать таймлайн observed events только по реальным опубликованным timestamp полям.
- [ ] **UX-305** — Отображать изменение числа nodes/edges/artifacts между явно выбранными опубликованными snapshots.
- [ ] **UX-306** — Показывать quantitative diff одной метрики с source/target/corner рядом с числом.
- [ ] **UX-307** — Добавить timing-slack distribution, если imported report предоставляет массив paths со slack/units.
- [ ] **UX-308** — Добавить PPA scatter только при наличии сопоставимых запусков и объявленных units/corners.
- [ ] **UX-309** — Создать provenance drill-down from any chart datum to exact published artifact.
- [ ] **UX-310** — Рисовать NoData вместо нулевых bar/charts, если измерение отсутствует.
- [ ] **UX-311** — Внести переключатель linear/log axes только где значения и смысл допускают это.
- [ ] **UX-312** — Ввести bounded binning/aggregation с явным числом скрытых точек и видимой методикой.
- [ ] **UX-313** — Поддержать keyboard accessible table fallback для каждого chart.
- [ ] **UX-314** — Проверить неверные единицы, NaN/Infinity, несравнимые corners и отсутствие данных отрицательными тестами.

## Архитектурные границы
- Графики не добавляют новых физических метрик и не проводят power/thermal/EDA simulation.
- Два разных corners, PDK, clock domains или units не смешиваются на общей оси без явного корректного преобразования.
- Сводные значения из UI-only calculations должны маркироваться как derived; не ставить Accepted/Verified.
- WinUI 3 + Microsoft.UI.Reactor (текущий pinned version); новые GUI components находятся только внутри WinUI.
- Внешние Contracts/Integration/ToolProviders/Traces/Presentation и CircuitWeave compiler остаются read-only API consumers.
- Любые сравнения/графики/заметки — UI observations, не повышение `NotRun`/`Unqualified`/`Blocked` в `Verified`.
- Не выполнять произвольные команды/загрузку, не обходить pinned tool execution и approval, не запускать никакой процесс из `Render()`.

## Фазы реализации внутри независимого PR
1. Считать текущую поддержку API и собрать минимальный read-only UI projection с явными no-data states.
2. Добавить bounded filters/navigation/accessible fallbacks; сохранить старую панель как fallback.
3. Проверить корректность при устаревшем/повреждённом snapshot, локальные ограничения, отмену и отсутствие новых привилегий.
4. Записать проверенные Windows screenshots, keyboard/Narrator/DPI и performance observations; непроведённое оставить `NotRun`.

## Definition of Done
- [ ] Все задачи UX-297…UX-314 реализованы либо явно перенесены с объяснением зависимостей; нельзя отметить фазу complete при скрытом gap.
- [ ] Новые компоненты собираются в действующем `CircuitWeave.Studio.WinUI.csproj` на поддерживаемой Windows/.NET 11 среде, без смены framework.
- [ ] Проверено поведение при NoProject, wrong SHA, Stale и missing artifact; UI не меняет опубликованные данные.
- [ ] Source/physical mapping исключительно exact, missing/ambiguous не домысливаются.
- [ ] QA-результаты и реальные ограничения задокументированы в PR; rollback локален WinUI.
- [ ] Ни один исходный файл вне `src/CircuitWeave.Studio.WinUI/**` не изменён.

## Факт на момент планирования
Эти возможности **не заявлены реализованными** существующей Studio. Спецификация ограничена доступными read-only APIs. При невозможности полного сценария без producer/Contracts change пункт остается `Blocked (outside UI scope)`, а не реализуется посредством гадания.

## Дополнительные задачи: Traceability · Evidence · Intelligence (15.11.2026)

> Эти критерии уточняют приёмку имеющихся UX-ID, не создают новых идентификаторов. Только WinUI/read-only UI projection: отсутствие upstream data, native approval или qualified evidence остаётся `Blocked (outside UI scope)`.

- [ ] Каждый KPI/chart datum подписывать с observed artifact/run/target/corner/constraints/unit/trust; UI-derived aggregates явно отделять от raw reported metrics.
- [ ] Не складывать/усреднять разные units, PDK, corners или несопоставимые targets; формула, фильтры и coverage доступны в explain-drilldown.
- [ ] Drilldown до raw report показывает источник наблюдения и ограничения, а отсутствие data/API не подменяется синтетическим PPA root-cause.
- [ ] Derived trends/regressions не дают verification proof; частичные данные не оцениваются как полный coverage.
- [ ] **Отрицательная приёмка:** чужие digests, отсутствие источника, stale scope, missing units и необоснованный вывод `Verified` не проходят; результаты Windows QA и upstream limitations фиксировать отдельно.

См. [общий аудит](TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md).
