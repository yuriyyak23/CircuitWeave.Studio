# S04 · Optimization — стратегия

**Цель.** Показать реальную последовательность компиляторных
преобразований и их влияние на HWIR/MLIR, без самостоятельной
оптимизации в Studio и без выдуманных метрик эффективности.

## Data prerequisites

Upstream CircuitWeave deterministic pass planner/executor owns
pass descriptions, dependencies, input/output IR digests, target flags,
status, timing and provenance. Existing Studio may have MLIR preview;
это НЕ полноценный pass-execution journal и не доказательство
equivalence. Если serial/pass DAG не опубликован, timeline должен
сообщать "Pass history unavailable".

## Экран: Pass Timeline + Diff

Левая панель: ordered pass list/graph (module-local FullyParallel,
BottomUp, Serial с producer-provided declarations), выбранный модуль,
wave dependencies, cancellation/result status. Центр: immutable
before/after graph or code diff with synchronized selection and
clear IR versions. Справа: pass identity, input/output digest,
time/worker count только если измерены, warnings, provenance/tool
identity. Внизу: exact deterministic pass diagnostics.

Главные действия: select pass; open input and output snapshots;
show unchanged/changed nodes by exact identities; compare module
specializations; copy report and export read-only diff; navigate back to HWIR
or forward to RTL только по published association.

## Запрет на выдуманные выводы

Do not infer optimization from differences of unrelated snapshots.
Не вычислять "area improved", "RTL equivalent", "frequency improved"
из числа узлов. Для area/power/timing нужны реальные измерения Stage 8
с library/corner/constraints. Pass completed != semantic preservation.
Источник pass/order должен быть в snapshot; sidecar PASS without
attestation remains unqualified.

## External providers and scope

CIRCT/MLIR toolchain exists under pinned producer/ToolBridge, не в UIv2.
No manual arbitrary pass pipeline editor, YAML/script execution,
plugin loading or hidden auto-run. Future "Run optimization" possible
only as explicit producer-owned approved workflow with immutable result,
separate PR, no execution from UI Render.

## Negative QA

Unknown pass name/option, changed tool version, inconsistent input/output digest,
missing child module, dependency cycle, "bottom-up" without corresponding
barrier, stale trace, partially available outputs: Blocked/NoData; do not
connect unrelated diffs. For absent pass log, show MLIR artifact viewer
without fictional passes. Correct timestamp units and logs must come
from actual producer.

## Phases

**S04-A** MLIR / pass artifact browser; **S04-B** typed pass journal
contract (producer-owned prerequisite), **S04-C** timeline+diff,
**S04-D** invariants/large-project QA;
**S04-E** bounded MLIR document navigation, catalog triage and exact decoded-text
coordinates (UI-only continuation, not an additional pass authority).
DoD: engineer identifies exactly which pass produced a selected
artifact, which inputs were consumed and what remains unverified,
without equating planner waves to executed optimization.
Core P09 and ToolBridge policy define backend boundaries.


## Срез фактической реализации / ограничений на 2026-11-17

**Проверенная база для S04-E:** `master`
`7bcc4c2c6a28d7d10971577e55ea5398980f77c9`, после слияния
[PR #25](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/25).
Эта секция различает **написанный код**, **выполненную приёмку** и
**upstream-зависимости**. Новое S04-E содержится в отдельном [Draft PR #32](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/32);
до его слияния оно не считается функцией `master`.

| Фаза | Состояние по исходникам | Достоверность / оставшийся барьер |
|---|---|---|
| S04-A | Реализован inspected MLIR preview reader | Только immutable artifact, SHA/size и decoded text; не pass history |
| S04-II | Реализованы exact tabs, lexical outline, independent text page diff и SHA-labeled copy | Отдельные снимки нельзя объявлять before/after |
| S04-D | Код bounded 96-artifact Explorer, пагинации, отменяемого поиска, независимого diff/копирования | Windows native regression, DPI/UIA/Narrator, p95/RSS — NotRun |
| S04-E | В Draft PR: фильтр inspected artifact ID/status, справедливое распределение глобальных search hits, переход по точному UTF-16 decoded offset, отдельные координаты diff и plain text, защита clipboard | Код/TEST-ONLY smoke; native Windows QA/CI обязательно отдельно |
| S04-B producer journal | Только [proposal](../Contracts/S04_PASS_EXECUTION_JOURNAL_PROPOSED.md) | Отсутствует нормализованный producer→Integration contract |
| S04-C genuine Pass Timeline | Blocked | Нет принятого журнала фактических выполнений с canonical input/output IR SHA, DAG, tool/target/policy pins |
| S04-D acceptance | Partial/NotRun | Нет Windows GUI screenshots, UIA/Narrator и benchmark evidence |

### Инварианты интерфейса для текущего MLIR Workbench

- Explorer filter рассматривает только ограниченные **inspected** entries
  принятых `StudioWorkspaceSession.Artifacts`; декодированные previews
  предоставляются только loader, до 8 штук, не читая файлы повторно.
  Выбор вкладки/диффа остаётся exact по project/revision/artifact/SHA.
- Find-all — **bounded fair sample**, а не exhaustive поисковый индекс.
  Каждый доступный артефакт имеет шанс попасть в первые результаты; незагруженные,
  усечённые и не показанные строки не исследуются и не описываются как совпадения.
- Offset — **UTF-16 code-unit position в decoded preview**, не оригинальный
  byte offset. CR/LF, невидимая часть строки (после 384 видимых символов),
  неверный digest и отсутствие preview ведут к отказу; никакого snap-to-nearest.
- Diff row number и source line number хранятся отдельно; Inspector показывает
  независимые левый/правый offsets и не выдаёт aligned row за HWIR node mapping.
- Clipboard содержит метки `UI-DERIVED`, оба SHA при диффе, очищенные
  непроверенные названия и ограниченные decoded prefixes. Эти данные нельзя
  импортировать обратно как подтверждение семантической эквивалентности.
- Все действия пассивны по отношению к EDA; approved external tools и
  independent verification не вызываются из S04 UI Render.

### Следующий producer-gated этап

Нужен versioned, полностью проверяемый `pass-execution-journal/v1`, где
**producer** публикует pass/run/module specialization, immutable canonical
входы/выходы, dependencies/waves/barriers, pinned executable+policy+target,
ошибки, измеренное время и полноту выдачи. **Studio Integration** проверяет
binding к accepted manifest bytes и fail-closed инварианты. Только после этого
можно строить S04-C наблюдаемый chronological timeline и действительно связанные
before/after views. Планы scheduler, кандидаты EXT16, text diff и
`BuildState` в такой журнал не превращаются.

### Приёмка S04-E после PR

1. Синтетические smoke: 8 насыщенных MLIR previews с одинаковыми lexical
   метками — fair search не скрывает поздние ключи; отказ для duplicate
   ID/foreign revision; filtering Decoded/Unsupported и invalid enum.
2. Координаты decoded UTF-16: CRLF, LF, ровно 384 доступных code units,
   скрытая часть 500-character строки, wrong SHA, отсутствующий preview.
3. UI: filtered catalog/active tab, window-local diff row vs source line,
   прыжок к UTF-16 offset, Unicode/High Contrast/Narrator focus; корректная
   stale/reload cancellation.
4. Native Windows: Release x64 + smoke, 1366×768 и 1440×900,
   DPI 100/125/150/200, Light/Dark/High Contrast, keyboard/UIA/Narrator,
   p95/RSS крупного preview и контроль отсутствия unsolicited EDA процессов.
   При отсутствии этих данных статус **NotRun**, не `PASS`.

[Журнал реализации фазы](migration/PLAN_S04-OPTIMIZATION.md) сохраняет историю
итераций, а не подменяет этот roadmap.
