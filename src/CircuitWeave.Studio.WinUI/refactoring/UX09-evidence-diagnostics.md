# UX09 — Verification Evidence, Formal Reports и Problems Table

> **Статус:** план, все задачи открыты. **Приоритет:** P1. **Отдельная поставка:** самостоятельный PR; UX-фаза не требует реализации остальных UX-фаз. **Разрешённые изменения:** только `src/CircuitWeave.Studio.WinUI/**`.

## Результат
Разграничить наблюдение, structural result, tool receipt и независимое доказательство; дать быстрый поиск инженерских проблем.

## Исходные файлы/адаптеры
- `Components/WorkbenchContent.cs (Verification, Diagnostics)`
- `Components/ExternalTools/FormalReportPanel.cs`
- `Components/ExternalTools/VeribleLintPanel.cs`
- `Components/WorkbenchSidePanels.cs (artifacts)`

## Закрываемые проблемы
- Разнородные diagnostic/evidence результаты представлены карточками и raw text.
- Status success внешнего инструмента легко перепутать с proof.
- Не хватает глобального Problems table и переходов к точным location.

## Независимый чек-лист пользовательского функционала
- [ ] **UX-157** — Создать Verification Dashboard с раздельными метриками execution, evidence, coverage и trust.
- [ ] **UX-158** — Добавить Evidence Tree по опубликованным стадиям и artifact identities.
- [ ] **UX-159** — Разделить Simulation, Formal, Equivalence и Coverage в независимые subsections.
- [ ] **UX-160** — Ввести Problems Table с фильтрами, поиском и виртуализацией.
- [ ] **UX-161** — Отображать severity, source, artifact, tool, message в отдельных колонках.
- [ ] **UX-162** — Создать переход к source position только при точном validated location.
- [ ] **UX-163** — Отличать parsing errors, tool failures, security refuses и proof-status.
- [ ] **UX-164** — Добавить хронологический список наблюдений с timestamp, если он опубликован.
- [ ] **UX-165** — Сохранить Raw Report Viewer с неизменённым содержимым.
- [ ] **UX-166** — Добавить Copy exact diagnostic code/message без потери данных.
- [ ] **UX-167** — Показывать provenance и digest для каждого evidence artifact.
- [ ] **UX-168** — Обозначать truncated/incomplete reports и пределы прочитанного.
- [ ] **UX-169** — Добавить Problems-only filter с возможностью увидеть full report.
- [ ] **UX-170** — Явно показывать Unknown/Unverifiable, не превращая их в success.
- [ ] **UX-171** — Дать экспорт читаемой UI summary с пометкой UNQUALIFIED и ссылками на evidence.

## Задачи разработки
- [ ] Свести только presentation data; право назначать Verified не переносить из CircuitWeave.
- [ ] ToolRunStatus.CompletedUnqualified никогда не отображать как proof pass.
- [ ] NoRun/Blocked различать от не найденного файла и пустого отчёта.
- [ ] Не изменять EvidenceExplorer/ToolProviders API и не парсить непроверенный external формат внутри WinUI сверх существующих контрактов.

## Проверяемые критерии готовности
- [ ] Все статусы отличаются словами и контекстом; зелёная галочка не маскирует NotRun.
- [ ] Problems table поддерживает большие репорты в bounded preview.
- [ ] Source navigation отказывает при отсутствующем/несовпадающем artifact digest.
- [ ] UI summary не претендует на signed attestation или formal proof.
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

> Это дополнение не меняет UX-ID, public API или scope; при отсутствующем upstream/independent authority показывать `Blocked (outside UI scope)` либо `Unmapped`, не реализовывать parser/runner в WinUI.

- [ ] Отделять tool invocation receipt, producer assertion, raw observation, independently qualified evidence и UI-derived summary — даже если сырая строка отчёта `PASS`.
- [ ] Evidence detail выводит published property/goal, subject, assumptions, bounds, tool identity, artifact SHA, coverage scope; отсутствие любого обязательного элемента заметно.
- [ ] Объяснять причину `Blocked/NotRun/Unqualified` по raw record, не агрегировать ноль ошибок или `CompletedUnqualified` в Verified.
- [ ] Каждое user-facing evidence summary должно давать обратный путь к исходному отчёту и явно отделять observation от proof scope.
- [ ] **Отрицательная приёмка:** чужие digests, missing source/relationship, различные corners и необоснованный `PASS` не создают cross-layer proof; фактические Windows QA, compiler/build, NotRun и upstream blockers описать раздельно.

См. [общий аудит](TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md).
