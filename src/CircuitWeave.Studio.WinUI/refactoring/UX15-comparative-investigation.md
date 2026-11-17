# UX15 — Investigation & Inter-Snapshot Comparison

> **Статус:** новый план по результатам аудита 15.11.2026; все задачи открыты. **Приоритет:** P1. **Независимый scope:** только `src/CircuitWeave.Studio.WinUI/**`. Не менять другие проекты, `master` и аппаратные артефакты в рамках реализации фазы.

## Цель и пользовательская ценность
Поддержать профессиональное сопоставление двух независимо загруженных и проверенных публикаций в UI без расширения producer/Contracts.

## Привязка к актуальным исходникам
- `StudioWorkbench.cs: один активный StudioWorkspaceSession, StudioWorkspaceLoader.OpenAsync и WorkbenchLoadGate`
- `WorkbenchContent.cs: текущие Architecture/Source Map/Verification panels`
- `WorkbenchNavigation.cs: WorkspaceIdentity, SnapshotRevision, SelectNode`

## Независимые задачи фазы (19)
- [ ] **UX-263** — Дать явный выбор primary и comparison project с отдельным подтверждением пользователем.
- [ ] **UX-264** — Не держать неограниченное число session snapshots; лимит сравнения — две принятые публикации, освобождать ресурсы.
- [ ] **UX-265** — Показывать две независимые карточки provenance: manifest, SHA, source identity, target/corner и read-only status.
- [ ] **UX-266** — Сопоставлять только заведомо совместимые типы артефактов; прочие показывать Unsupported/Unavailable.
- [ ] **UX-267** — Создать side-by-side Workspace Overview: modules, nodes, edges, artifacts, statuses.
- [ ] **UX-268** — Добавить таблицу количественных изменений HWIR с безопасным раздельным подсчётом.
- [ ] **UX-269** — Показать Add/Remove/Changed только по exact stable identifiers; fallback — two lists without matches.
- [ ] **UX-270** — Наглядно обозначить Ambiguous и Unmapped, отсутствие связи не трактовать как удаление аппаратной функции.
- [ ] **UX-271** — Реализовать compare view для двух RTL/MLIR текстов без утверждения semantic equivalence.
- [ ] **UX-272** — Сделать unified change list, фильтры по artifact kind и status.
- [ ] **UX-273** — Показывать raw reported PPA для каждого run с units и corners; не считать результаты сравнимыми без matching target/corner.
- [ ] **UX-274** — Разделять reported metrics, UI-derived deltas и inferred unavailable.
- [ ] **UX-275** — Добавить paired navigation: выделенный объект слева/справа только по accepted mapping, без name guess.
- [ ] **UX-276** — Сохранять selection/focus у каждого сравниваемого snapshot отдельно.
- [ ] **UX-277** — При watcher refresh показывать stale warning для соответствующей стороны, не менять baseline незаметно.
- [ ] **UX-278** — Дать swap sides и reset comparison без изменения файлов.
- [ ] **UX-279** — Обеспечить понятный fallback для проекта без RTL/physical/evidence.
- [ ] **UX-280** — Включить сравнение в печатный/экспортируемый summary только по явному действию пользователя.
- [ ] **UX-281** — Протестировать mismatched projects, stale revisions, broken SHA, 884-node large snapshot и отсутствие сопоставлений.

## Архитектурные границы
- Второй snapshot может быть импортирован только через существующий StudioWorkspaceLoader с действующими лимитами; UI не изобретает новый file reader.
- Совпадение имени модуля, signal или net не равняется доказанному соответствию.
- Сопоставление является UI-only структурным обзором, не equivalence/proof; одна и та же схема может оптимизироваться иначе.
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
- [ ] Все задачи UX-263…UX-281 реализованы либо явно перенесены с объяснением зависимостей; нельзя отметить фазу complete при скрытом gap.
- [ ] Новые компоненты собираются в действующем `CircuitWeave.Studio.WinUI.csproj` на поддерживаемой Windows/.NET 11 среде, без смены framework.
- [ ] Проверено поведение при NoProject, wrong SHA, Stale и missing artifact; UI не меняет опубликованные данные.
- [ ] Source/physical mapping исключительно exact, missing/ambiguous не домысливаются.
- [ ] QA-результаты и реальные ограничения задокументированы в PR; rollback локален WinUI.
- [ ] Ни один исходный файл вне `src/CircuitWeave.Studio.WinUI/**` не изменён.

## Факт на момент планирования
Эти возможности **не заявлены реализованными** существующей Studio. Спецификация ограничена доступными read-only APIs. При невозможности полного сценария без producer/Contracts change пункт остается `Blocked (outside UI scope)`, а не реализуется посредством гадания.

## Дополнительные задачи: Traceability · Evidence · Intelligence (15.11.2026)

> Эти критерии уточняют приёмку имеющихся UX-ID, не создают новых идентификаторов. Только WinUI/read-only UI projection: отсутствие upstream data, native approval или qualified evidence остаётся `Blocked (outside UI scope)`.

- [ ] Перед семантическим или PPA сравнением проверить source/target/PDK/corner/constraints/toolchain/units; при несовместимости показывать side-by-side `NotComparable`.
- [ ] Разделить artifact change, structural change, reported metric delta и independently supported behavioral conclusion; первые три не доказывают последнее.
- [ ] При 1:N, missing stable mapping и одинаковых названиях показывать Ambiguous/Unmapped вместо фальшивых add/remove; у двух сторон независимые source digests.
- [ ] В итоговом diff дать two-sided provenance, scope и причину невозможности определить root cause без достаточного evidence.
- [ ] **Отрицательная приёмка:** чужие digests, отсутствие источника, stale scope, missing units и необоснованный вывод `Verified` не проходят; результаты Windows QA и upstream limitations фиксировать отдельно.

См. [общий аудит](TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md).
