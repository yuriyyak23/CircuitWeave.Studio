# UX18 — UI Quality Lab, Visual Regression & Usability Metrics

> **Статус:** новый план по результатам аудита 15.11.2026; все задачи открыты. **Приоритет:** P0. **Независимый scope:** только `src/CircuitWeave.Studio.WinUI/**`. Не менять другие проекты, `master` и аппаратные артефакты в рамках реализации фазы.

## Цель и пользовательская ценность
Создать измеримую и воспроизводимую систему приёмки для 15+ сложных Reactor/WinUI views; не объявлять качество по одной сборке.

## Привязка к актуальным исходникам
- `src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj: Reactor 0.1.0-preview.18, WinAppSDK 2.6.6-experimental`
- `StudioWorkbench.cs: bounded loading/watcher/cancel/read-only`
- `tests/CircuitWeave.Studio.Workbench.Smoke/Program.cs: уже существующий внешний smoke, только читать`

## Независимые задачи фазы (19)
- [ ] **UX-315** — Создать локальный QA matrix всех основных views и состояний NoProject, Loaded, Stale, Blocked, Unqualified.
- [ ] **UX-316** — Организовать WinUI-only developer playground для дизайн-токенов и стандартных controls, исключить его из production navigation.
- [ ] **UX-317** — Добавить детерминированные fixture-driven UI examples без претензии на hardware evidence.
- [ ] **UX-318** — Ввести screenshot baseline matrix для Light/Dark/System/HighContrast.
- [ ] **UX-319** — Добавить screenshot cases для 100/125/150/200% DPI и Windows text scaling.
- [ ] **UX-320** — Проверять keyboard traversal по всей иерархии областей с фиксацией focus.
- [ ] **UX-321** — Тестировать Narrator/Accessibility Insights/Inspect, экспонируя status и selection текстом.
- [ ] **UX-322** — Сделать сценарии UI Automation для open/close tabs, navigation, select/refresh/cancel при доступном Windows test host.
- [ ] **UX-323** — Сделать ручной native picker QA: denied/cancel/return/repeated-open, без подмены CLI тестом.
- [ ] **UX-324** — Ввести performance dataset tiers 0/10/100/884/10k/100k items с допущением, что large tiers могут требовать partitioning.
- [ ] **UX-325** — Измерять p50/p95 UI response latency on input, filter, scroll, tabs и canvas zoom.
- [ ] **UX-326** — Измерять количество realized UI elements и рост RSS/managed/unmanaged memory.
- [ ] **UX-327** — Проверять resource cleanup после project switch, panel unmount, tool session cancellation.
- [ ] **UX-328** — Проверять stale async completion после Refresh/Watcher/Project Switch/Window Close.
- [ ] **UX-329** — Фиксировать Reactors version/WinAppSDK version/Windows build/DPI/GPU в каждом QA отчёте.
- [ ] **UX-330** — Добавить визуальный и accessibility regression checklist к каждой будущей UX фазе.
- [ ] **UX-331** — Отделить reported test evidence (observed) от unexecuted manual checks (NotRun).
- [ ] **UX-332** — Проверять трёхфазное состояние trial/fallback/rollback без миграции проектных артефактов.
- [ ] **UX-333** — Составить тестовый отчёт о current baseline и fail-closed limitations без внедрения новых CI workflow вне разрешённой папки.

## Архитектурные границы
- Фаза строго WinUI-only: тестовый CLI/harness, golden fixture и scripts можно создавать только под src/CircuitWeave.Studio.WinUI; не менять solution/workflows/tests иных проектов.
- Windows UI Automation/Narrator and actual native GUI execution нельзя подтверждать Linux-only build или текстовыми fixtures.
- Telemetry в этой фазе локальная/opt-in, по умолчанию ничего не передавать по сети.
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
- [ ] Все задачи UX-315…UX-333 реализованы либо явно перенесены с объяснением зависимостей; нельзя отметить фазу complete при скрытом gap.
- [ ] Новые компоненты собираются в действующем `CircuitWeave.Studio.WinUI.csproj` на поддерживаемой Windows/.NET 11 среде, без смены framework.
- [ ] Проверено поведение при NoProject, wrong SHA, Stale и missing artifact; UI не меняет опубликованные данные.
- [ ] Source/physical mapping исключительно exact, missing/ambiguous не домысливаются.
- [ ] QA-результаты и реальные ограничения задокументированы в PR; rollback локален WinUI.
- [ ] Ни один исходный файл вне `src/CircuitWeave.Studio.WinUI/**` не изменён.

## Факт на момент планирования
Эти возможности **не заявлены реализованными** существующей Studio. Спецификация ограничена доступными read-only APIs. При невозможности полного сценария без producer/Contracts change пункт остается `Blocked (outside UI scope)`, а не реализуется посредством гадания.

## Дополнительные задачи: Traceability · Evidence · Intelligence (15.11.2026)

> Эти критерии уточняют приёмку имеющихся UX-ID, не создают новых идентификаторов. Только WinUI/read-only UI projection: отсутствие upstream data, native approval или qualified evidence остаётся `Blocked (outside UI scope)`.

- [ ] QA matrix включает exact relation, ложный name match, чужой SHA, stale scope, `PASS` без independent proof и разные physical corners.
- [ ] Snapshot/screenshot/UIA тест проверяет текстовые trust-state и переход к raw evidence; синтетическая fixture не является silicon signoff.
- [ ] Разделить реальный native run, captured observation, qualified producer evidence и неисполненный Windows QA; screenshots без provenance не считать доказательством.
- [ ] Ручной UX regression фиксирует отмену и запрещённый handoff без изменения принятого snapshot.
- [ ] **Отрицательная приёмка:** чужие digests, отсутствие источника, stale scope, missing units и необоснованный вывод `Verified` не проходят; результаты Windows QA и upstream limitations фиксировать отдельно.

См. [общий аудит](TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md).

## Current Windows acceptance refresh (2026-11-17)

Partial native observations now exist; the initial PR #21 rows above remain a
historical baseline. On the live loaded sample workspace, Tool Center showed
`Available: 0`, passive inspection `NOT RUN`, and no receipts. Clearing the
filter exposed 75 matches on seven pages; UIA Next/Previous moved to page 2 and
back, then `gtkwave` was restored. A direct keyboard sample after focusing the
search field produced 42 distinct UIA focus names through capability/trust
filters and several result-card actions, ending at GTKWave's passive Inspect
file action. No card action was activated. This does not prove full list
virtualization or keyboard traversal across all pages.

The opt-in Windows harness now verifies the Studio executable basename,
records scenario labels as operator-declared except for its exact NoProject
text check, bounds/redacts UIA names, and limits screenshot/report inputs before
hashing. PowerShell 5.1 parser and fixture-contract checks pass. A Loaded UIA
run observed 100% DPI and active-document checks for Architecture, Source Map
and Verification; a full HWIR Graph route pass remains intermittent although a
separate targeted UIA activation reached that view. A synthetic wrong managed
assembly SHA was rejected before PNG access. No screenshot was captured and no
EDA tool was inspected or launched.

Still NotRun: Narrator/Accessibility Insights, full multi-page keyboard order,
other DPI/theme/text-scale combinations, screenshot visual baselines, native
picker cancel/ACL behavior, input-to-paint latency, XAML realization/memory
cycles, and fresh/stale/ACL-denied profile acceptance. UX18 remains partial.
