# S06 · Simulation & Waveforms — стратегия

**Цель.** Инструмент исследования временного поведения, сравнения
retire/cycle observations и поиска first mismatch. Источник графика —
только опубликованные наблюдения с их реальными временны́ми единицами,
а не вычисленные UI "правильные" значения.

## Input scope

UIv2: StudioWorkspaceSession.Signals/Timeline/RetireTraces,
published VCD/FST artifact references and exact inspections.
Studio Traces: VCD header, bounded preview, indexed time queries,
candidate retire alignment.
Producer/RTL simulator: actual run identity (RTL digest, stimulus,
clock/reset, toolchain/config, timescale and start/end provenance);
do not infer this run from a bundled sample VCD.

## Экран — инженерная временная диаграмма

Слева signal tree/search, selected/pinned rows, width/type and
grouping. Центр занимает **time ruler + waveform rows**, синхронные
scroll/zoom, cursor and A/B markers, previous/next observed edge.
Справа inspector: exact signal ID, VCD code, value at cursor,
Unknown before initial sample, timestamp and source relation (if known).
Снизу Events / Retire / First Mismatch / Diagnostics, отдельная
панель external viewer. Timebase conversion only when timescale
published and parsed; otherwise "ticks", not invented ns.

Waveform projection draws step changes at observed timestamps; no
interpolation between samples, unsupported vector values remain
X/Z/unknown, aliases share observed code only where provided. Plot
redraw must use bounded viewport from indexed data, not all events
over 100k native controls. Multiple signals use one ruler and
one logical horizontal time interval. No text-first screen with
the plot below long explanations.

## Scenarios

1. Open waveform tab with known published VCD; show top 8 signals
   and visible ruler immediately; choose/filter/pin actual signals.
2. Zoom to cursor, jump to exact timestamp, inspect unknown states.
3. Compare Golden vs RTL retire traces as **candidate alignment**
   with independently supplied mapping and explicit mismatch;
   never promote this comparison to proof.
4. Open approved GTKWave / Surfer externally using exact captured
   VCD identity + pinned runtime, explicit one-use approval and
   staging/cleanup controls provided by existing ToolCenter/bridge.
5. Export SVG/CSV of visible observations labeled "UI visualization,
   not simulation evidence"; do not write into immutable publication.

## Separate source categories

- Published workspace VCD: manifest-linked, hash-checked; run metadata
  may still be missing.
- Operator-selected file: separately inspected local selection,
  not claimed to belong to current project.
- Bundled sample VCD: explicitly **Demo**, not real simulation result.

## Evidence, tool and negative gates

Actual compile/run (Icarus/Verilator/vvp) is producer/approved tool work;
the UI cannot launch it by tab navigation. No clock/retire
equivalence without independent verifier. No generated clock from
transitions, no invented time units. Stale viewer consent, changed
VCD bytes, missing index, impossible cursor, alias mismatch,
truncated/dense rows, huge file, missing timebase, cancelled query:
explicit failure/Unknown with prior snapshot preserved.

## Phases / DoD

**S06-A** signal tree+timing canvas (bounded preview);
**S06-B** indexed time window, cursor/markers, virtual rows;
**S06-C** retire/cycle inspection + candidate first mismatch;
**S06-D** approved external viewer handoff;
**S06-E** scale, keyboard/UIA, no-tool-launch QA.

Done: waveform visible before vertical scrolling at 1440×900,
8+ pinned observed rows share ruler, zoom/pan preserve exact ticks,
dense-100k preview does not freeze dispatcher, no sample mistaken
for verified RTL execution. Studio P6/P7/P8 are upstream integration
references; complex FST/GHW delegated to external tools.

## Реализация и текущий статус — 17 ноября 2026

Этот раздел — **операционный статус фактического consumer-кода**, отдельно от
целевой UX-стратегии выше. Базовый срез: Studio `master`
`7bcc4c2c6a28d7d10971577e55ea5398980f77c9`. Влитые
инкременты: [S06-B indexed viewport, PR #18](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/18),
[S06-B cursor/search, PR #24](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/24).
Следующий S06-B/S06-E инкремент — [**Draft PR #27**](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/27), см.
[Stage IV implementation & evidence](migration/PLAN_S06-SIMULATION.md).
Исходная стратегия остаётся нормативной целью; запись Draft не равна мерджу
или выполненному native acceptance.

| Подфаза | Фактическая реализация на базовом master | Готовность / оставшийся gate |
|---|---|---|
| S06-A · waveform preview | Встроенный Reactor canvas, signal tree / поиск, 8 видимых pinned строк, exact raw VCD ticks, X/Z, aliases | Реализовано в исходниках; DPI/клавиатура/UIA не подтверждены отдельным запуском |
| S06-B · indexed waveform | SHA-bound PinnedVcdIndex, carry-in, 100 событий/страница, до 64 pinned, multirow renderer, cursor/A-B/seek/zoom; worker search 100k и явный Probe exact tick | Реализовано в исходниках; полный 100k-events benchmark и Windows GUI-QA **NotRun** |
| S06-B · previous/next beyond page | Stage IV добавляет SHA-checked per-code sparse-index поиск ближайшего строгого соседнего tick вне viewport-page; отсутствие перехода отличается от неполного bounded scan | **Draft source implementation**, не квалифицирован как сборка или native UX |
| S06-C · retire / first mismatch | Только текстовый Blocked/Unmapped; нет exact digest-bound RTL/VCD/Golden/retire/cycle mapping | **Blocked** на producer contract и независимую evidence authority |
| S06-D · external GTKWave / Surfer | GTKWave имеет отдельные prepare-only preview и explicit one-use open action через pinned host; Surfer/FST handoff отсутствует | GTKWave wiring implemented; native action/UIA/keyboard/DPI/process acceptance `NotRun` (см. [technical debt](../../../../docs/technical-debt/TODO.md#uiv2-td-05--gtkwave-handoff-in-uiv2-simulation)); Surfer/FST остаются gated |
| S06-E · scale/accessibility | Cancellable worker/UIA labels/native Canvas/статусы, точный поиск сигналов; Stage IV добавляет bounded edge navigation | **Partial**. Windows DPI 100–200%, 1366×768/1440×900, Narrator/UIA, p95/RSS, zero-EDA-process instrumentation **NotRun** |

**Семантика:** `Observed` — только событие из фактически принятого VCD;
`BeforeFirstObservation` — событие до курсора отсутствует;
`Unresolved` — неполный индексированный поиск (например, лимит 32 MiB).
Для Prev/Next `Complete + null` значит подтверждённый край наблюдений
конкретного сигнала, `!Complete` — неизвестно, не край. Вариант
`Unqualified` не превращается в Verified через курсор, alias, hash или
один лишь факт запуска GUI. Physical time — только из timescale принятого
и повторно SHA-проверенного VCD; иначе только raw ticks.

**Следующие независимые шаги:** native Windows x64 Release/smoke;
подтверждённое открытие HybridCPU VCD со скриншотами в 1440×900 и 1366×768;
устойчивость при 100k signals/dense pages, p95/RSS; клавиатурные
Ctrl/arrow/selection и UIA/Narrator; многорядное paginated dense inspection;
UI-only экспорт CSV/SVG с маркировкой not evidence; отдельный approved
external viewer handoff. Retire/first mismatch запускать **только**
после версионированного digest-bound контракта producer. Полный DoD S06
**не достигнут**.
