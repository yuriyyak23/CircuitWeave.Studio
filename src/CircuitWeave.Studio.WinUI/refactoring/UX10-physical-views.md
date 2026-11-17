# UX10 — Physical, Timing, PPA и spatial data presentation

> **Статус:** план, ни один пункт не отмечен выполненным. **Приоритет:** P1. **Форма реализации:** собственный независимый PR. **Кодовая граница:** только `src/CircuitWeave.Studio.WinUI/**`.
> Другие UX-пакеты могут улучшить внешний вид, но отсутствие любого из них не должно блокировать изолированный PR этой фазы: сохранить существующие представления как fallback.

## Цель
Подготовить полезный read-only визуальный слой для имеющихся физических отчётов, не разрабатывая собственный OpenROAD/KLayout или EDA signoff engine.

## Кодовые точки
- `Components/WorkbenchContent.cs (физические views отсутствуют в основной навигации)`
- `src/CircuitWeave.Studio.Presentation/External/Physical/PhysicalReportProjection.cs — read-only, не менять`
- `src/CircuitWeave.Studio.Presentation/External/Physical/PhysicalGuiHandoff.cs — Blocked, не менять`

## Выявленные проблемы
- Разнородные PPA/timing отчёты не представлены как рабочая CAD-область.
- Физический GUI handoff сейчас fail-closed; UI не должен маскировать это.
- Physical data нельзя проецировать на RTL по совпадению имён.

## Независимый пул задач фазы
- [ ] **UX-172** — Добавить Physical Overview с real PPA summary только из имеющихся метрик.
- [ ] **UX-173** — Добавить Timing Report Table по опубликованному OpenSTA report.
- [ ] **UX-174** — Отображать WNS/TNS только если они действительно прочитаны.
- [ ] **UX-175** — Представлять Critical Paths Explorer при наличии данных paths.
- [ ] **UX-176** — Ввести сортировку timing paths по slack/delay с единицами.
- [ ] **UX-177** — Поиск endpoints по exact identifiers.
- [ ] **UX-178** — Разделить timing corners и не объединять их без модели сопоставления.
- [ ] **UX-179** — Отображать area breakdown при наличии annotated metrics.
- [ ] **UX-180** — Показывать Power Summary только из валидных power reports.
- [ ] **UX-181** — Добавить Physical Artifact Browser по manifest и observed hashes.
- [ ] **UX-182** — Показывать отдельную GUI handoff entry для KLayout/OpenROAD только как Blocked до разрешения через существующий broker.
- [ ] **UX-183** — Делать read-only layout navigation через квалифицированный external viewer, не собственный layout engine.
- [ ] **UX-184** — Подсвечивать placed objects только при точном physical identity mapping.
- [ ] **UX-185** — Показывать IR-drop heatmap только при наличии пространственных PDN observations.
- [ ] **UX-186** — Добавлять thermal overlay только при наличии geometry/thermal field/corner.
- [ ] **UX-187** — Добавлять RC parasitic overlay только при наличии net/segment mapping.
- [ ] **UX-188** — Делать Physical Inspector с точными HWIR/RTL связями только из подтверждённых relations.

## План реализации
- [ ] Основной компонент PhysicalDashboard использует существующие read-only PhysicalReportProjection descriptors/receipts.
- [ ] Unavailable metrics не преобразовывать в нули и не вычислять новые signoff numbers в UI.
- [ ] Сведения о target, PDK, Liberty/SDC, corner, runs и hash показывать как часть контекста.
- [ ] Никакого разблокирования PhysicalGuiHandoff, исполнения Tcl/Python/EDAs или изменения внешних проектов.
- [ ] Переносимые данные отображать в таблицах и ограниченных диаграммах, geomaps — только при наличии координат.

## Definition of Done
- [ ] Отсутствующие physical data отображаются как NotAvailable/NotRun, а не фиктивная heatmap.
- [ ] Неверные/старые digest и mismatched corners не создают cross-probe.
- [ ] Доступен bounded timing report UI; KLayout/OpenROAD не запускаются без разрешения существующих границ.
- [ ] Малые и большие данные не приводят к неисправности остальных tabs.
- [ ] На Windows выполнена сборка `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64`; логи приложены к PR.
- [ ] Проверены current/empty/stale/corrupt публикации и UI-only навигация; результаты GUI/manual tests указаны честно.
- [ ] Изменения PR остаются в WinUI, внешние проекты, producer, Contracts, ToolProviders и форматы не тронуты.

## Неизменяемые границы
- Обязательны WinUI 3, Microsoft.UI.Reactor и read-only опубликованные данные.
- Запрещено запускать процессы в `Render()` или обходить signed/approval/sandbox limits.
- Никакого повышения `NotRun`, `Blocked`, `Unqualified`, `StructuralOnly` до `Verified`.
- UI projections могут фильтровать/сравнивать отображение, но не создавать аппаратные факты и не мутировать evidence.
- Feature можно откатить локально до старой панели без изменений остальных проектов.

## Дополнительные задачи: Traceability · Evidence · Intelligence (15.11.2026)

> Это дополнение не меняет UX-ID, public API или scope; при отсутствующем upstream/independent authority показывать `Blocked (outside UI scope)` либо `Unmapped`, не реализовывать parser/runner в WinUI.

- [ ] Сопоставимость physical metrics проверяет target, PDK, tool/version, constraints SHA, corner, units, run; совпадающее имя net не означает physical identity.
- [ ] Текущий `PhysicalReportProjection` ограничен текстовыми метриками OpenSTA/OpenROAD/nextpnr; не предполагать доступность DEF/SPEF/PDN coordinates и точных timing-to-RTL relations.
- [ ] Для placed cell/timing/RC/IR/thermal показывать отдельно наличие данных, exact cross-probe и поддержку viewer; при отсутствии пространственных точек heatmap недоступна.
- [ ] Сохранить `PhysicalGuiHandoff` Blocked до существующего квалифицированного broker, без реализации tool execution в WinUI.
- [ ] **Отрицательная приёмка:** чужие digests, missing source/relationship, различные corners и необоснованный `PASS` не создают cross-layer proof; фактические Windows QA, compiler/build, NotRun и upstream blockers описать раздельно.

См. [общий аудит](TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md).
