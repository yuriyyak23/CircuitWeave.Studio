# Приоритеты реализации и границы последовательных PR

Этот документ — roadmap предложений, не фиксация выполненных задач.
Разделять независимые UI, producer и security integration PR. Никакого big-bang
переноса старого Studio и не переписывать StudioWorkbench целиком.

## Состояние внедрения P0 на 17.11.2026

**UXV2-BASE:** PR #20 слит: компактная четырёхосевая capability matrix,
явный первый запуск и строгая идентичность HWIR SHA/size. Recent, реальная
демонстрационная публикация и адаптивные панели остаются открытыми.

**UXV2-DOCS II:** в отдельном PR предложены bounded MRU/Back/Forward
stage/utility вкладок, native Ctrl+O/W/Tab/Shift+Tab, Alt+Left/Right,
stage key projectId/revision и защита старых callbacks. Исходники и
тестовые сценарии описаны в [журнале фазы](../implementation/UXV2_DOCS_PHASE_II.md).
**Сборка, smoke и native UIA/Narrator/DPI ещё не подтверждены.**
SHA-bound artifact tabs, split/docking, focus restore, Command Palette/Find/F12
остаются отдельными следующими инкрементами. Эта строка не означает
готовность hardware execution или proof.

## P0 — общий shell и первый сценарий

**PR UXV2-BASE**: first-run, accepted publication chooser, Recent, sample-labeled demo,
Stage Overview with four-axis capability, common document title/empty states,
consistent menu/TabView behavior, Inspector/Output, resizable panes.
NoProject и MissingToolStates должны быть удобны и не скрывать реальные данные.
Не создавать second importer/runner.

**PR UXV2-DOCS**: stable typed tab keys (project/revision/artifact SHA),
focus/MRU/close/split, exact selection, stale rollback; keyboard and Narrator QA.
Blocking quality gates: 1366×768/1440×900, DPI, incorrect SHA, refused project,
revisions. Ни одна вкладка не начинает EDA.

## P0/P1 — content-first Stage 1, 3, 5, 6

Следующий план, не текущая реализация:
- **S01** Source editor + semantic inventory, ownership Roslyn upstream.
- **S03** HWIR graph canvas, hierarchy/table fallback, bounded indexed graph.
- **S05** RTL document + diagnostics; external netlist view provider separately.
- **S06** waveform rasterization/indexed viewport and trace; GTKWave viewer
  handoff uses existing approved bridge after security QA.

Эти этапы дают видимую пользу на реально опубликованном demo/producer project.
Разделить каждый на view read-only и optional external provider, разные PR.

## P1 — Stage 2, 4, 7

- **S02** Bindings matrix, IP provider/candidate qualifications, lock diff.
- **S04** pass chronology + immutable before/after diffs ONLY if producer
  provides actual pass outputs; otherwise skeleton + no report.
- **S07** independent evidence matrix, formal report ingestion and first
  mismatch diagnostics only when exact trusted scope exists.

## P2 / dependency-gated — Stage 8

- **S08-A** physical report schemas + negative validators owned by producer/
  existing Studio contracts, not UIv2; distinguish STA/placement/routing/DRC/LVS.
- **S08-B** report-only Physical Dashboard, units/corners/scopes and artifact links.
- **S08-C** optional approved external launches only if separate authority/security
  and native QA pass; no local "Run OpenROAD" button by default.

## Per-stage delivery sequence (repeat for S01–S08)

1. Inventory existing contract, artifacts, current readers and real upstream status.
2. Establish exact view model (read-only) and typed NoData/Blocked errors.
3. Build content-first UI, unit tests of projection and identity/staleness.
4. Verify negative cases (wrong SHA, ambiguous mapping, wrong revision, absent tool).
5. Windows native screenshot, keyboard/UIA/Narrator and performance acceptance.
6. Optional external provider through one-use handoff in a separate gated PR.
7. Only then mark stage *viewer implemented*; **never** infer a stage *executed*.

## Dependency table

| Stage | Can build viewer from existing publications? | Additional gate |
|---|---|---|
| 01 | SourceInventory/CapturedSourceTexts when present | Roslyn exact identity for mapping |
| 02 | HardwareBindings artifact inspection | Resolver/lock/evidence for qualification |
| 03 | Graph nodes/edges | Canonical semantics for validated claims |
| 04 | MLIR artifacts when present | Pass provenance + before/after digests |
| 05 | RtlText/SystemVerilog artifact when present | Backend/mapping for exact cross-probe |
| 06 | VCD catalog/timeline, retire JSONL when present | Timebase and independent comparison |
| 07 | Verification reports/receipts when present | Independent verifier admission |
| 08 | No UIv2 physical report adapter yet | Versioned report schema + corner/units/target |

## Delivery metrics

Product: first-run task success, find module/source/signal in ≤3 intentional
navigation actions, content visible in initial viewport, task failure recovery.
Tech: stable UI at target DPI, bounded memory/latency, cancellation/revision
guards, zero unsolicited external processes, no unsupported claims.
Release: build+smoke is necessary but not sufficient; native Windows GUI
and provenance/evidence negative QA mandatory.
