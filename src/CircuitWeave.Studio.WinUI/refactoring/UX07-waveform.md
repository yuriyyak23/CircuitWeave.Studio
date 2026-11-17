# UX07 — Waveform Timeline, signal browser, cursors и viewer handoff

> **Статус:** план, все задачи открыты. **Приоритет:** P0. **Отдельная поставка:** самостоятельный PR; UX-фаза не требует реализации остальных UX-фаз. **Разрешённые изменения:** только `src/CircuitWeave.Studio.WinUI/**`.

## Результат
Преобразовать имеющиеся bounded VCD transitions из списков в реальное временное представление, не создавая универсальный FST/GHW engine.

## Исходные файлы/адаптеры
- `Components/WorkbenchContent.cs (Waveforms: paged signals/transitions)`
- `Components/ExternalTools/WaveformViewerPreviewPanel.cs`
- `src/CircuitWeave.Studio.Traces — read-only, не менять`

## Закрываемые проблемы
- Waveforms выводятся главным образом списками событий.
- Нет привычного инженерного временного контекста и выделенного signal set.
- UI должен сохранять значения X/Z и времена без интерполяции.

## Независимый чек-лист пользовательского функционала
- [ ] **UX-121** — Нарисовать bounded VCD digital timeline по уже индексированным опубликованным transitions.
- [ ] **UX-122** — Синхронизировать горизонтальную временную прокрутку signal rows и ruler.
- [ ] **UX-123** — Реализовать zoom in/out по времени и Fit to Range.
- [ ] **UX-124** — Добавить time cursor с точными units.
- [ ] **UX-125** — Добавить два пользовательских marker cursors.
- [ ] **UX-126** — Показывать delta time между маркерами без произвольного округления.
- [ ] **UX-127** — Добавить signal hierarchy tree по опубликованным scopes.
- [ ] **UX-128** — Внедрить поиск по полным signal names/IDs.
- [ ] **UX-129** — Позволить закреплять сигналы в read-only view-state.
- [ ] **UX-130** — Группировать список сигналов по module/scope.
- [ ] **UX-131** — Предлагать bin/hex/decimal display только для известной ширины и корректных битов.
- [ ] **UX-132** — Сохранять различия 0/1/X/Z и Unknown на графике и подсказках.
- [ ] **UX-133** — Подсвечивать опубликованные transitions без выдуманных edges.
- [ ] **UX-134** — Добавить Jump to Next/Previous transition.
- [ ] **UX-135** — Реализовать Go to Timestamp с проверкой bounds/timescale.
- [ ] **UX-136** — Показывать видимый timescale и единицы измерения.
- [ ] **UX-137** — Помечать aliases и одинаковые signal identities, если известны.
- [ ] **UX-138** — Создать Inspector для выбранного сигнала: scope, width, values, origin.
- [ ] **UX-139** — Сохранять выбранные UI signals отдельно от VCD/manifest.
- [ ] **UX-140** — Экспортировать изображение видимого окна с подписью scale.
- [ ] **UX-141** — Добавить контекстный GTKWave handoff через уже существующее approved action, без автозапуска.
- [ ] **UX-142** — Сохранить таблицу transitions как fallback при недоступной timeline.

## Задачи разработки
- [ ] Использовать только уже индексированные bounded VCD и существующий pagination reader; не расширять лимиты parser.
- [ ] Не вводить автоматический запуск GTKWave/Surfer/Wellen, только проверенный one-use approval.
- [ ] Виртуализировать signal rows и рисовать ограниченное число visible transitions/ticks.
- [ ] Временной zoom — viewport projection; ни один sample не интерполировать.

## Проверяемые критерии готовности
- [ ] 0/1/X/Z, aliases, timescale и timestamps точно соответствуют импортированному VCD.
- [ ] При огромном файле UI ограничивает visible workload и предлагает внешний viewer.
- [ ] Открытие вкладки и zoom не запускают процесс и не изменяют VCD.
- [ ] Смена snapshots сбрасывает недействительные сигнал/время по identity.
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

- [ ] Отображать при cross-probe bit-range, VCD/signal digest, timescale и опубликованный `net-to-signal` relation; похожее имя не является mapping.
- [ ] Source/RTL/witness→waveform переход проверяет snapshot и temporal scope; X/Z, aliases и неизвестное clock alignment не интерполируются.
- [ ] Отделять observed transitions от UI-derived cursor deltas и formal witness, не заявлять verified behavior по одной осциллограмме.
- [ ] **Отрицательная приёмка:** чужие digests, missing source/relationship, различные corners и необоснованный `PASS` не создают cross-layer proof; фактические Windows QA, compiler/build, NotRun и upstream blockers описать раздельно.

См. [общий аудит](TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md).
