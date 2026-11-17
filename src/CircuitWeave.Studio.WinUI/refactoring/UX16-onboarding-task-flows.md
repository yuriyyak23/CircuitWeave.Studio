# UX16 — First-run Onboarding & Task-Oriented Workflows

> **Статус:** новый план по результатам аудита 15.11.2026; все задачи открыты. **Приоритет:** P1. **Независимый scope:** только `src/CircuitWeave.Studio.WinUI/**`. Не менять другие проекты, `master` и аппаратные артефакты в рамках реализации фазы.

## Цель и пользовательская ценность
Снизить сложность первого запуска и перегрузку инструментами: от пользователя спрашивается инженерная задача, а не точный путь к 10 различным ToolProvider panels.

## Привязка к актуальным исходникам
- `StudioWorkbench.cs: NoProject/Tools/File/Modules screens`
- `Components/ExternalTools/InstallationReportPanel.cs: declared vs installed and inspected`
- `Components/ImportWizard/ImportWizardWindow.cs: пять шагов мастера`

## Независимые задачи фазы (15)
- [ ] **UX-282** — Сделать Welcome screen с ясными вариантами Open Publication / Explore Artifact / Inspect Tools / Import C# Template.
- [ ] **UX-283** — Добавить Recent Publications из UI preferences с проверкой доступности при каждом открытии.
- [ ] **UX-284** — Ввести режим Guided Task: Explore Hardware Structure на существующих опубликованных graph artifacts.
- [ ] **UX-285** — Ввести Guided Task: Inspect Source & RTL; недоступные шаги оформлять как NotAvailable.
- [ ] **UX-286** — Ввести Guided Task: Inspect Waveforms, показывая ограничения встроенного VCD просмотра и внешний handoff.
- [ ] **UX-287** — Ввести Guided Task: Diagnose Build Evidence без превращения инструментального success в proof.
- [ ] **UX-288** — Ввести Guided Task: Inspect Physical Report только если есть соответствующие published observations.
- [ ] **UX-289** — Отображать checklist missing prerequisites: project, artifact, tool pin, runtime DLL, permission.
- [ ] **UX-290** — Сделать статусную карту workflows по инструментам: passive inspect, explicit run, blocked.
- [ ] **UX-291** — Добавить первый экран обучения навигации с отключаемыми подсказками и понятными keyboard shortcuts.
- [ ] **UX-292** — Добавить краткий словарь терминов HWIR/RTL/PDK/SPEF/NotRun/Unqualified в локальные help panels.
- [ ] **UX-293** — Разработать универсальный контекстный empty state с причины → действия, без ложных утверждений.
- [ ] **UX-294** — Добавить безопасную кнопку Copy diagnostics для настройки tools, без автоматической отправки наружу.
- [ ] **UX-295** — Ввести user-facing progress/cancel для длительных import/UI projections, сохранив прежний snapshot.
- [ ] **UX-296** — Проверить workflow вручную на пустом профиле, без инструментов, с source-only и с реальным published project.

## Архитектурные границы
- Onboarding не скачивает приложения и не запускает EDA без existing explicit approvals.
- Не считать downloaded metadata, source-only checkout и configured pin подтверждённым working provider.
- Не прятать Blocked/NotRun, а объяснять ограничения и безопасные следующие шаги.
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
- [ ] Все задачи UX-282…UX-296 реализованы либо явно перенесены с объяснением зависимостей; нельзя отметить фазу complete при скрытом gap.
- [ ] Новые компоненты собираются в действующем `CircuitWeave.Studio.WinUI.csproj` на поддерживаемой Windows/.NET 11 среде, без смены framework.
- [ ] Проверено поведение при NoProject, wrong SHA, Stale и missing artifact; UI не меняет опубликованные данные.
- [ ] Source/physical mapping исключительно exact, missing/ambiguous не домысливаются.
- [ ] QA-результаты и реальные ограничения задокументированы в PR; rollback локален WinUI.
- [ ] Ни один исходный файл вне `src/CircuitWeave.Studio.WinUI/**` не изменён.

## Факт на момент планирования
Эти возможности **не заявлены реализованными** существующей Studio. Спецификация ограничена доступными read-only APIs. При невозможности полного сценария без producer/Contracts change пункт остается `Blocked (outside UI scope)`, а не реализуется посредством гадания.

## Дополнительные задачи: Traceability · Evidence · Intelligence (15.11.2026)

> Эти критерии уточняют приёмку имеющихся UX-ID, не создают новых идентификаторов. Только WinUI/read-only UI projection: отсутствие upstream data, native approval или qualified evidence остаётся `Blocked (outside UI scope)`.

- [ ] Добавить read-only guided path выбрать published object → exact relation → raw evidence → разбор limitations; недоступные шаги показывать disabled.
- [ ] Physical guided task должен различать наличие report, наличие exact correspondence и наличие qualified conclusion; не показывать demo как реальное наблюдение.
- [ ] Checklist причин должен различать wrong digest, отсутствующий producer relation, incompatible corner и Blocked native sandbox.
- [ ] **Отрицательная приёмка:** чужие digests, отсутствие источника, stale scope, missing units и необоснованный вывод `Verified` не проходят; результаты Windows QA и upstream limitations фиксировать отдельно.

См. [общий аудит](TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md).
