# UX08 — Processor Overview, SMT/Lane Matrix и Retire Trace Explorer

> **Статус:** план, все задачи открыты. **Приоритет:** P1. **Отдельная поставка:** самостоятельный PR; UX-фаза не требует реализации остальных UX-фаз. **Разрешённые изменения:** только `src/CircuitWeave.Studio.WinUI/**`.

## Результат
Структурировать реальные CPU metadata и retire observations без генерации выдуманных значений регистров и без аппаратного симулятора.

## Исходные файлы/адаптеры
- `Components/WorkbenchContent.cs (CPU Inspector, Retire Traces)`
- `Components/WorkbenchSidePanels.cs (module inventory)`
- `StudioWorkspaceSession published traces — read-only API`

## Закрываемые проблемы
- CPU Inspector преимущественно список модулей/instances.
- Реальные временные данные и retire records трудно сопоставлять.
- Название CPU/SMT не должно создавать фиктивные состояния.

## Независимый чек-лист пользовательского функционала
- [ ] **UX-143** — Создать Processor Overview по имеющейся архитектурной publication.
- [ ] **UX-144** — Сделать иерархическое представление подтверждённых CPU functional blocks.
- [ ] **UX-145** — Представлять ALU/Memory/Control/Interfaces только для действительно опубликованных блоков.
- [ ] **UX-146** — Показывать SMT/Lane Matrix лишь при наличии настоящих probe artifacts.
- [ ] **UX-147** — Ввести virtualized Retire Events Table с колонками identity, PC, opcode, timestamp.
- [ ] **UX-148** — Группировать события по SMT context при наличии field.
- [ ] **UX-149** — Фильтровать retire по PC/opcode/sequence без переупорядочивания original evidence.
- [ ] **UX-150** — Отображать published Golden-vs-RTL comparison, не вычислять новый hardware oracle внутри UI.
- [ ] **UX-151** — Явно выделять первый опубликованный mismatch, если он подтверждён входным результатом.
- [ ] **UX-152** — Переходить из retire row к source/RTL только при exact map.
- [ ] **UX-153** — Создать event timeline на основе достоверных временных полей.
- [ ] **UX-154** — Сделать отдельный список incomplete/unknown events, не скрывая их.
- [ ] **UX-155** — Показывать counts и доступность SMT contexts, не делать выводов о функциональности CPU.
- [ ] **UX-156** — Синхронизировать с waveform time только при подтверждённом clock/time mapping.

## Задачи разработки
- [ ] Разделить CPU overview, RetireEventTable, ComparePanel и TemporalView локальными props.
- [ ] Не менять CPU contracts и не эмулировать 4 SMT/8 lanes внутри Studio.
- [ ] Список модулей сохранить как fallback для публикаций без probes.
- [ ] Отображать отдельное Unknown/NotRun сообщение для отсутствующего register/memory state.

## Проверяемые критерии готовности
- [ ] Пустые probes не создают значения регистров, такты и состояния.
- [ ] Разные CPU snapshots не объединяются по одному PC без identity.
- [ ] Масштабная retire таблица виртуализирована.
- [ ] UI не выполняет Golden stepping или RTL simulation.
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

- [ ] Retire event показывает run, SMT/lane, PC, sequence, temporal domain и provenance только при фактической публикации; PC не уникальный cross-run ключ.
- [ ] `First mismatch` отображать с reported checker/assumptions/scope; producer assertion не является независимой Golden↔RTL proof.
- [ ] Jump retire→source/RTL/waveform только при exact map и подтверждённом time/clock correspondence; иначе Unmapped.
- [ ] **Отрицательная приёмка:** чужие digests, missing source/relationship, различные corners и необоснованный `PASS` не создают cross-layer proof; фактические Windows QA, compiler/build, NotRun и upstream blockers описать раздельно.

См. [общий аудит](TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md).
