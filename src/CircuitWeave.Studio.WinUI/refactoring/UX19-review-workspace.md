# UX19 — Review Sessions, Local Notes & Safe Report Export

> **Статус:** новый план по результатам аудита 15.11.2026; все задачи открыты. **Приоритет:** P2. **Независимый scope:** только актуальный UI `src/CircuitWeave.Studio.WinUI/**`. Не менять другие проекты, `master` и аппаратные артефакты в рамках реализации фазы. `src/CircuitWeave.Studio.WinUI/**` — исторический UI и не является целью следующей реализации.

## Цель и пользовательская ценность
Добавить профессиональный процесс инженерного ревью с локальными UI-аннотациями и экспортом отчёта без изменения исходной публикации и без синхронизации в сеть.

## Привязка к актуальным исходникам
- `src/CircuitWeave.Studio.WinUI/StudioWorkbench.cs`: immutable workspace and selected node
- `src/CircuitWeave.Studio.WinUI/Components/WorkbenchNavigation.cs`: snapshot-aware identity / revision
- `src/CircuitWeave.Studio.WinUI/Components/WorkbenchSidePanels.cs`: contextual inspection
- `src/CircuitWeave.Studio.WinUI/Components/WorkbenchContent.cs`: Evidence / Diagnostics

## Независимые задачи фазы (17)
- [ ] **UX-334** — Ввести Review Session с именем, явно выбранным snapshot digest и временем создания как локальное предпочтение.
- [ ] **UX-335** — Добавить bookmarks с exact object IDs и workspace identity, без записи в manifest.
- [ ] **UX-336** — Разрешить локальные заметки к выбранному объекту в отдельном read-only-adjacent panel.
- [ ] **UX-337** — Хранить отдельные аннотации только в локальной UI-папке с защищённым форматом, не в публикации.
- [ ] **UX-338** — Проверять пользовательские заметки и layout prefs как недоверенный UI input, ограничивая строки/размер.
- [ ] **UX-339** — Отображать orphaned bookmarks после project switch как stale, не открывая чужую публикацию.
- [ ] **UX-340** — Добавить curated list выбранных objects/diagnostics/artifacts для итогового review.
- [ ] **UX-341** — Позволить в отчёт добавлять screenshot только явно выбранного UI view.
- [ ] **UX-342** — Сделать preview экспортируемого отчёта с маркировкой sources, tool receipts и trust states.
- [ ] **UX-343** — При включении артефактных фрагментов предупреждать о путях, proprietary source и потенциальных секретах.
- [ ] **UX-344** — Не добавлять полный исходный код/HDL в отчёт по умолчанию; только выбранные фрагменты после согласия.
- [ ] **UX-345** — Ввести Copy Safe Summary, не копируя случайно absolute paths и raw tokens.
- [ ] **UX-346** — Создать local Export Report (Markdown/JSON) как отдельное user-approved действие с безопасным выбором пути.
- [ ] **UX-347** — Надписать в отчёте `UI review only — not a hardware proof, not a signoff` и реальные limitations.
- [ ] **UX-348** — Указывать в отчёте captured snapshot SHA и факт stale/unknown provenance.
- [ ] **UX-349** — Проверять collision-safe запись новых review files, отказ доступа и отмену без модификации существующих файлов.
- [ ] **UX-350** — Тестировать отсутствие network calls, перекрёстных ссылок между проектами и доступность экспорта с клавиатуры.

## Архитектурные границы
- Отдельные заметки хранятся только в UI-local preferences/sidecar вне immutable artifact directories; действующие source/RTL/VCD/HWIR остаются без записи.
- Ссылки/закладки не должны становиться правом доступа к произвольным локальным файлам или URL.
- Экспорт выполняется только по явному действию, с предпросмотром приватных данных и точных scopes.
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
- [ ] Все задачи UX-334…UX-350 реализованы либо явно перенесены с объяснением зависимостей; нельзя отметить фазу complete при скрытом gap.
- [ ] Новые компоненты собираются в действующем `CircuitWeave.Studio.WinUI.csproj` на поддерживаемой Windows/.NET 11 среде, без смены framework.
- [ ] Проверено поведение при NoProject, wrong SHA, Stale и missing artifact; UI не меняет опубликованные данные.
- [ ] Source/physical mapping исключительно exact, missing/ambiguous не домысливаются.
- [ ] QA-результаты и реальные ограничения задокументированы в PR; rollback локален WinUI.
- [ ] Ни один исходный файл вне `src/CircuitWeave.Studio.WinUI/**` не изменён.

## Факт на момент планирования
Эти возможности **не заявлены реализованными** существующей Studio. Спецификация ограничена доступными read-only APIs. При невозможности полного сценария без producer/Contracts change пункт остается `Blocked (outside UI scope)`, а не реализуется посредством гадания.

## Дополнительные задачи: Traceability · Evidence · Intelligence (15.11.2026)

> Эти критерии уточняют приёмку имеющихся UX-ID, не создают новых идентификаторов. Только WinUI/read-only UI projection: отсутствие upstream data, native approval или qualified evidence остаётся `Blocked (outside UI scope)`.

- [ ] Локальные user notes явно отделять от фактов producer; bookmark имеет snapshot/artifact/semantic scope и становится stale при их смене.
- [ ] Каждый вывод exported review связывать с source digest, tool/target/corner/constraints (когда опубликованы), relation status и пределами UI-derived объяснения.
- [ ] Report показывает evidence included/missing и `UI review only`, не `Passed`/signoff/attestation; сырой tool PASS не повышает trust.
- [ ] Перед экспортом просматривать sensitive paths, IP, исходные фрагменты и tool logs; Cancel не создаёт файл и не меняет hardware snapshot.
- [ ] **Отрицательная приёмка:** чужие digests, отсутствие источника, stale scope, missing units и необоснованный вывод `Verified` не проходят; результаты Windows QA и upstream limitations фиксировать отдельно.

См. [общий аудит](TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md).
