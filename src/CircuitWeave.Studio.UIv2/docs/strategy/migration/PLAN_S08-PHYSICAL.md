# S08 · Physical Reports, Timing и PPA — план переноса и закрытия UX-фазы

**Приоритет:** P2. **Owner:** UIv2 read-only presentation; исключения требуют отдельного владельца. **Нормативная стратегия:** [08-PHYSICAL.md](../08-PHYSICAL.md), [DATA-AND-TRUST](../DATA-AND-TRUST.md), [ACCEPTANCE](../ACCEPTANCE.md), [External Tools Roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md).

## 1. Ценность и границы

Перенести действительно работающие пользовательские возможности старого `CircuitWeave.Studio.WinUI` в `CircuitWeave.Studio.UIv2` **аддитивно**: существующие UIv2 рабочие экраны не переписывать, только закрывать недостающие сценарии. Факт наличия C# кода в старом приложении не означает успешной native Windows QA. Статусы `Present`, `NotRun`, `Unqualified`, `Blocked`, `Stale`, `Qualified` и `Verified` не взаимозаменяемы.

**Непреодолимая граница:** Версионированный physical producer schema и signoff verification пока gated; не домысливать числа.

## 2. Точки интеграции в UIv2

| Файл или каталог UIv2 (`master`) | Что расширять |
|---|---|
| [Views/PhysicalWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/PhysicalWorkspacePage.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Physical](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Physical) | Актуальный компонент / архитектурная точка интеграции |
| [Tooling/ToolReadiness.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Tooling/ToolReadiness.cs) | Актуальный компонент / архитектурная точка интеграции |

Открытие публикаций — только через `StudioWorkspaceLoader` и существующий `ReadOnlyProjectGateway`. При переносе проверять контракты/вызовы, **не переносить слепо** старый `StudioWorkbench`/ToolBridge/парсер/registry.

## 3. Backlog — весь выявленный недостающий функционал

- [ ] **S08-PHYSICAL-T01.** Сохранить существующий S08 prerequisites, candidates, exact host-pinned EXT13 metrics и неподтверждённое сравнение.
- [ ] **S08-PHYSICAL-T02.** Перенести старую композицию Timing/Area/Power/Placement/Route/DRC/LVS как отдельные read-only вкладки с NoData для отсутствующих источников.
- [ ] **S08-PHYSICAL-T03.** Все WNS/TNS/path/area/power values допускать только по producer report binding: runId/top/target/PDK/corner/units/constraints/RTL and report SHA.
- [ ] **S08-PHYSICAL-T04.** Раздельно показывать observed candidate, unqualified parsed measurement и qualified signoff без заимствования статуса.
- [ ] **S08-PHYSICAL-T05.** Сравнение двух reports допускать лишь при совместимом target/corner/units/constraints и независимых run IDs.
- [ ] **S08-PHYSICAL-T06.** Обеспечить bounded metrics, histogram fallback, exact source references и copy/export marked unqualified.
- [ ] **S08-PHYSICAL-T07.** Не внедрять layout engine/OpenROAD process; внешний viewer handoff только с explicit host authorization и native QA.

## 4. План поставки отдельными PR

1. **Inventory + contracts:** проверить реально подключённые old handlers и текущий UIv2 API; составить матрицу «есть / partial / blocked», зафиксировать producer owner. Никакого переименования `NotRun` в `Verified`.
2. **Read-only view model + UI:** подключить только валидированные `StudioWorkspaceSession`/artifact identities; использовать bounded projections, cancellation и существующие WinUI 3/Reactor controls. Оставить явные empty/blocked states.
3. **UX wiring:** tab/focus/Inspector/selection/Command Palette интегрировать в текущий shell; не создавать второй navigation/host; внешние инструменты — только existing approved integration.
4. **Negative smoke + native gates:** написать сценарии, выполнить на .NET 11 Windows, получить логи, screenshots/UIA/Narrator/DPI и zero unsolicited process observation. Обновить strategy ledger и acceptance отдельным коммитом.

**Зависимости:** `UXV2-BASE` → `UXV2-DOCS` (точные artifact tabs) → соответствующая функциональная стадия. `UXV2-COMPARE` и `UXV2-TRACE` можно развивать параллельно после закрепления typed identity. Producer/tool/verification contracts являются отдельными gates, не частью UI PR.

## 5. Definition of Done и отрицательная приёмка

- [ ] Все T-задачи отмечены `Implemented`, `Partial` либо `Blocked (owner/dependency)`, с указанием исходника/коммита и причины; никаких ложных done.
- [ ] NoProject, absent, wrong SHA/size, duplicate IDs, stale revision, denied ACL, cancel/timeout и ambiguous mapping fail closed; старый принятый snapshot сохраняется при отказе новой публикации.
- [ ] В Render нет произвольных filesystem/process/network/EDA операций; запуск только explicit approval существующего host (если вообще применимо).
- [ ] Подтверждены `dotnet build`/smoke на Windows .NET 11, GUI/Narrator/UIA, High Contrast, 1366×768 и 1440×900, DPI 100/125/150/200%, focus/keyboard, performance и отсутствие спонтанных дочерних процессов.
- [ ] Документация фазы обновлена с доказательствами, снимками экрана, результатами тестов, `NotRun` для непроведённых проверок и отдельными upstream blocker issues.

## Draft-инкремент physical comparison gate, 18.11.2026

- **Partial, not merged:** `PhysicalObservationProjection.Compare` now refuses unrelated accepted sessions/revisions; already existing `Build` enforces exact EXT13 report and manifest/size/SHA, explicit OpenSTA time-unit config, ASIC Liberty / OpenROAD technology or FPGA device. No default session report admission from a candidate.
- **Blocked:** versioned producer-side signoff tuple (target/PDK/corner/constraints/library/units/method/run) and independent evidence gate; power, timing-path/STA path IDs, placements, thermal/DRC/LVS and qualified signoff. Dedicated UXV2-COMPARE dual-session workflow is a separate owner/dependency; report delta is UI arithmetic, not equivalence.
- **Checks (test-only, NotRun at authoring):** absent time unit + configuration produces no physical metric; mismatched accepted session scope produces no PPA delta. Windows/.NET 11 CI log, UIA/Narrator, DPI and zero-external-process confirmation must be recorded separately after actual jobs/gates.

## PHYS-01 · Bounded physical observation copy

Partial T06. The existing inspector offers an explicit clipboard action for
an admitted host-bound EXT13 report. The summary is marked Unqualified and
includes the digests, scope and display units already validated by the
projection. Raw report body, paths and inferred measurements are excluded.
The read-only report selection and comparison picks are scoped to the exact
accepted session and revision. There are two targeted checks in the active
PhysicalWorkspaceSmoke entry point. Windows build, smoke and clipboard
acceptance remain NotRun until their steps are observed. Histogram fallback
and producer-owned signoff inputs remain open.

## PHYS-02 · Same-scope aggregate metric comparison

The A/B report panel now presents every shared metric through the existing
comparison gate, with both observed values, their common unit and the
unqualified delta. An incompatible pair has no derived values. The Timing
view labels the aggregate values table as the fallback while its host-bound
EXT13 report has no path samples for a histogram. The producer path samples,
signoff scope and native acceptance remain open.

## S08-LOC · Russian UI chrome

Partial SET-02. The selected saved/draft `UiLanguage` now flows through
`StudioRoot` → `WorkspaceRouter` → `PhysicalPageProps`. The Physical workbench
localizes its panes, fixed headings, instructions, empty states, controls and
accessibility names in Russian. Artifact IDs, producer metrics, report text,
readiness/evidence states, digests and physical values are left verbatim; this
does not change report admission or qualification. Focused UIv2 smoke covers
the language map and checks that status/format identifiers stay unchanged.
Local `dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke/CircuitWeave.Studio.UIv2.Smoke.csproj --no-restore`
passed 861 checks; `dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj --no-restore`
succeeded with 0 errors and 83 warnings.
Native language switching, UIA/Narrator, DPI and High Contrast acceptance
remain `NotRun`; S01–S07 localization remains open.

### Native layout spot-check 23.11.2026

At 100% scale in the accepted MultiplyWord publication, the localized
`СОСТОЯНИЕ АРТЕФАКТА` prerequisite heading was clipped by its fixed 115-DIP
column. It now wraps; Release x64 build passed with 0 warnings/errors, the
pure UIv2 smoke passed 1,041 checks, and a native screenshot confirmed the
whole heading across two lines. The page still reports `Unsupported` physical
reports/signoff and `Unknown` execution/evidence. Full-page and multi-scale
layout, Narrator and High Contrast remain `NotRun`.

## External Tools integration handoff · PHYS-EXT-01

**State:** Consumer projections are partial; actual stage execution is Blocked. At Core `23c01bf5baeb1377a1317e2523a25f96713a1c75`, `Sky130HdPhysicalPreflight` and `Sky130HdStageReceiptInspector` define a data-only nominal Sky130HD profile and an ordered stage chain. The chain names Yosys synth, OpenROAD floorplan/place/CTS/route/extract/area/power, OpenSTA setup/hold, Magic DRC and Netgen LVS. These are caller-supplied observations: the inspector explicitly does not execute EDA, authenticate execution, or grant signoff. HardwareBridge `2be1784125193911ea635cbf4ce0661b0b4a4bda` was inspected read-only; its current compiler-capture work does not establish physical input/output ownership.

UIv2 already has bounded EXT13 report observations, but no producer binding for a full stage run. The shared pinned process bridge is not sufficient on its own: native Physical GUI handoff remains fail-closed until the reviewed handle-pinned input broker and host UI integration exist. Keep all stage actions unavailable and all claims below `Verified` until the queue's PHYS-EXT-01 unlock conditions pass. UI layout/focus items are tracked in [Studio technical debt](../../../../../docs/technical-debt/TODO.md).

Required owner contract before adapter implementation: exact target/PDK revision/corner/voltage/temperature; accepted RTL/netlist, SDC, Liberty/LEF/RC collateral IDs and SHA-256; fixed stage/tool/version identity; ordered consumed/produced artifact IDs and hashes; run ID and bounded report bytes; independent authenticated execution provenance. A chain hash or caller-supplied ToolAuditRecord is not proof. HardwareBridge changes remain out of scope unless its owner assigns an explicit producer-contract component there.

Checks this iteration: read-only source/contract inspection only. No EDA executable was launched. No adapter, host action, or process smoke was added; runtime pins, actual OpenROAD/OpenSTA execution, cancellation/timeout/overflow, report publication and physical signoff remain `NotRun`/`Blocked` as specified in the queue.

## Core stage-contract smoke · 2026-11-23

Read-only Core inspection at dirty HEAD `23c01bf5baeb1377a1317e2523a25f96713a1c75` found `tests/CircuitWeave.CWINT16.Sky130Hd`. After the initial `--no-restore` attempt reported missing cached `Microsoft.CodeAnalysis.Analyzers` 5.9.0, ordinary project restore succeeded; no Core source files were edited. `dotnet run --project tests/CircuitWeave.CWINT16.Sky130Hd/CircuitWeave.CWINT16.Sky130Hd.csproj --no-restore` then exited 0: 57 data-only assertions and 24 synthetic stage-chain checks. The stage-chain checks reject missing/reordered stages, wrong tool pins, changed stage inputs/outputs, timeout/truncation, stale SDC/PDK associations and forged receipts; the positive synthetic chain remains report-only. The test output says native ToolBridge invoked: NO and physical signoff BLOCKED. This validates Core's data contract only; it does not unlock a Studio adapter or authenticate a real execution receipt.

## Publication and lineage availability recheck · 2026-11-23

Read-only search of Core `artifacts` found no available `studio.project.json` declaring the stage-chain, Sky130HD or physical EDA output roles. The current Core inspector binds stage role names to hashes in caller-supplied DTOs; its unkeyed digest and `ToolAuditRecord` do not authenticate execution. Core's accepted RTL digest/receipt are claims without Studio publication artifact IDs or Source/HWIR endpoints. HardwareBridge's allowed subtree still has compiler-capture/closure changes only and no physical stage binding. Therefore Source ↔ HWIR ↔ RTL remains `Unmapped`; no Studio-side parser or launcher is justified yet. Unlock with owner-exported exact artifact IDs/SHA, revision, endpoints, and lineage in a bounded publication consumed through `StudioWorkspaceLoader`, plus the reviewed handle-pinned broker. See the [External Tools queue](../../../../../docs/roadmap/External_Tools_Integration_Queue.md). EXT13 remains a 45-assertion read-only/data contract smoke; native EDA and signoff remain `NotRun`/`Blocked`.

## Studio consumer recheck · 2026-11-23

On dirty Studio HEAD `6dc41b37c8da8bd64cc55be836bc911a641af86a`, Release UIv2 smoke passed **1,045 checks** and the independent EXT13 physical host-contract smoke passed **45 assertions** (`--no-restore`). The UI checks retain absent/unknown/not-supported statuses for missing physical inputs and reports and reject stale, duplicate, wrong-digest and ambiguous bindings. A new catalog regression check fixes OpenROAD/OpenSTA to the `Physical` / `Published report only` route and prevents either catalog item from being described as an executable capability. EXT13 confirms native launch stays refused before approval/executor callbacks when the secure broker is absent. No EDA process was launched. This does not satisfy the producer export or authenticated execution gate; actual physical flow and native UI acceptance remain `NotRun`.
