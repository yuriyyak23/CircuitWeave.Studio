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
**S04-D** invariants/large-project QA.
DoD: engineer identifies exactly which pass produced a selected
artifact, which inputs were consumed and what remains unverified,
without equating planner waves to executed optimization.
Core P09 and ToolBridge policy define backend boundaries.
