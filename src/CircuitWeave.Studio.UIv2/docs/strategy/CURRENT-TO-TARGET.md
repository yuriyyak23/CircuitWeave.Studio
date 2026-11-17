# Current master → target UX: актуализированная карта разрывов

**Срез:** `master` `7bcc4c2c6a28d7d10971577e55ea5398980f77c9`, PR #20 merged, 17.11.2026. Подробная [текущая сводка фазы](PHASE_PROGRESS.md). Предыдущая таблица по двум скриншотам NoProject и ранним текстовым заглушкам более не отражает актуальный source code.

| Стадия | Реализованный UIv2 viewer (источник, не native QA) | Следующий UX шаг | Блокер владения producer/authority |
|---|---|---|---|
| S01 C# | Accepted captured-source editor, tree, bounded search, source-only facts | Native scrolling/selection, exact artifact document tab | Roslyn per-member source→HWIR authority |
| S02 Bindings | Dense matrix, triage, lock diff, negative reasons | Native large-table keyboard navigation and blocked scope UX | resolver/evidence/qualified IP |
| S03 HWIR | Bounded directed graph, hierarchy/table, exact HWIR admission | 10k-node large dataset viewport, graph focus/MRU | Canonical semantic and mapping provenance |
| S04 Optimization | Read-only MLIR workbench, independent pinned diff, search/paging | Producer pass timeline integration only from actual journal | Exact pass in/out digests, ordered pass receipt |
| S05 RTL | Read-only SystemVerilog editor, netlist bit connectivity, diagnostics | Exact RTL signal navigation/visibility in artifact tabs | Accepted RTL↔source proof and safe external gate |
| S06 Simulation | В master после PR #18/#24: синхронные 8-row canvas/ruler, SHA-bound multirow index, carry-in, cursor probe, scope tree, 100k worker signal search, pin/page, A/B ticks; без симулятора/verification claim | Stage IV [Draft #27](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/27): exact indexed Prev/Next через 100-event page; затем native keyboard/UIA/perf, dense pagination, условный retire viewer | Отдельно: digest-bound simulator run, VCD/RTL/Golden/retire clock mapping, approved external viewer host; Windows native QA NotRun |
| S07 Verification | Bounded evidence matrix, formal report inspection and compare | Qualified assumptions/witness first mismatch only with true scope | Independent verifier |
| S08 Physical | Prerequisites, report inventory, conditional host-pinned EXT13 metrics | Real producer report target/corner/unit selection | Typed independently admitted physical contracts |

## Shared P0 progress

**Merged**: initial WinUI shell, native menu, eight-stage TabView, accepted publication picker, stale retention, four-axis overview and exact HWIR manifest SHA/size/top admission (PR #20/21).

**UXV2-DOCS iteration proposed**: native routed Ctrl+O / Ctrl+Tab / Ctrl+Shift+Tab / Ctrl+W / Ctrl+P / Ctrl+Shift+P / Esc, session-revision MRU, bounded quick navigation and allowlisted UI commands. This must be built and reviewed on Windows; tests are source-added, **not yet PASS**.

**Not complete:** persistent revalidated Recent, genuine bundled demo, exact artifact document tabs/split, Back/Forward and F12 exact mapping, resizing/keyboard+UIA QA; qualified verification/physical flows require upstream contracts.

## Trust and release gate

Viewer presence ≠ stage execution or hardware qualification; observed tool output ≠ accepted evidence. Normal Studio import must remain read-only. Test-only fixtures are not a demonstration dataset. 1366×768/1440×900, DPI 100–200%, keyboard focus/Narrator, real HybridCPU publication, wrong hash/stale/cancelled and zero unsolicited EDA processes require **native QA evidence** before this phase can be marked complete.
